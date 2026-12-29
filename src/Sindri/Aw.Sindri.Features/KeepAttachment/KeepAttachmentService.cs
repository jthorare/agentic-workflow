using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.KeepAttachment;

/// <summary>
/// Stores a person's file where the agent it is meant for can read it.
/// Ported from Clawban, rust/apps/mac/src/screens/quick_task/files.rs at aba9edb. See NOTICE.md.
/// </summary>
internal sealed class KeepAttachmentService(ICallerContextAccessor callers, IBoardCards cards, IViewReader views, IWorkflowRunStore runs, IFleetStates fleet, IAgentScreen screen, IAttachmentStore store)
    : IService<KeepAttachmentRequest, KeepAttachmentResponse>
{
    public async ValueTask<Result<KeepAttachmentResponse>> Handle(KeepAttachmentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "giving an agent a file") is { } refused)
        {
            return refused;
        }

        if (request.Bytes is not { Length: > 0 and <= AttachmentFolder.MaxBytes })
        {
            return SindriErrors.InvalidInput.With("A file is 1 byte to 20 MB");
        }

        var owner = await Owner(request, cancellationToken).ConfigureAwait(false);
        if (owner.IsError)
        {
            return owner.Error;
        }

        var kept = await store.Keep(owner.Value, request.Bytes, request.Name, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        // why: looked at last, when the file is here: a question can come up while it uploads
        var held = request.Session is { } session && !await MayType(session, cancellationToken).ConfigureAwait(false);
        return new KeepAttachmentResponse(kept.Value.Id, kept.Value.Path, held);
    }

    // why: a path pasted into a question would answer it. The app names a launched session by the name Sindri gave it; its state file has the agent's own id.
    private async ValueTask<bool> MayType(string session, CancellationToken cancellationToken)
    {
        var at = session.IndexOf('/', StringComparison.Ordinal);
        if (at <= 0 || !AgentId.TryFrom(session[..at], out var provider) || !SessionId.TryFrom(session[(at + 1)..], out var id))
        {
            return false;
        }

        var named = new SessionRef(provider, id);
        var launches = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var launch = launches.IsError ? null : AttachmentConversation.Latest(launches.Value, new HashSet<string>(StringComparer.Ordinal) { id.Value });
        SessionId?[] own = [id, launch?.SessionId, launch?.ReportedSessionId];
        SessionRef[] all = [.. own.OfType<SessionId>().Select(i => new SessionRef(provider, i))];
        var asking = fleet.Read(all, cancellationToken) is { IsSuccess: true } states && states.Value.Any(static s => s.State == HookState.Asking);
        return !asking && await screen.TakesText(named, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<string>> Owner(KeepAttachmentRequest request, CancellationToken cancellationToken)
    {
        if (request is { Card: not null, Session: not null })
        {
            return SindriErrors.InvalidInput.With("Name a card or a session, not both");
        }

        if (request.Card is { } named)
        {
            if (!BoardCardId.TryFrom(named, out var card) || !AttachmentFolder.IsCard(card))
            {
                return SindriErrors.CardNotFound.With("No such card");
            }

            var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
            return read.IsError ? read.Error : read.Value is null ? SindriErrors.CardNotFound.With($"No card {card.Value}") : card.Value;
        }

        return request.Session is { } session ? await OfSession(session, cancellationToken).ConfigureAwait(false) : AttachmentFolder.NoCard;
    }

    // A session Sindri started has the folder its sandbox was planned with: its run's card, else its own. Any other has the folder of the card it is linked to.
    private async ValueTask<Result<string>> OfSession(string session, CancellationToken cancellationToken)
    {
        var id = LaunchReference.Session(session);
        var launches = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (launches.IsError)
        {
            return launches.Error;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal) { id };
        if (AttachmentConversation.Latest(launches.Value, ids) is { } launch)
        {
            return await OfLaunch(launch, AttachmentConversation.First(launches.Value, launch.SessionId ?? launch.ReportedSessionId) ?? launch, cancellationToken).ConfigureAwait(false);
        }

        var links = await views.List<SessionLinkRow>(ViewNames.SessionLinks, cancellationToken).ConfigureAwait(false);
        return links.IsError
            ? links.Error
            : links.Value.FirstOrDefault(l => string.Equals(l.Session.Value, id, StringComparison.Ordinal))?.Card is { } linked ? linked.Value : AttachmentFolder.NoCard;
    }

    // The card Sindri put on this launch's run, else on the run that began the conversation; else the folder of the launch that began it.
    private async ValueTask<Result<string>> OfLaunch(LaunchRow launch, LaunchRow first, CancellationToken cancellationToken)
    {
        var own = await TriggerOf(launch, cancellationToken).ConfigureAwait(false);
        var began = await TriggerOf(first, cancellationToken).ConfigureAwait(false);
        if (own.IsError || began.IsError)
        {
            return own.IsError ? own.Error : began.Error;
        }

        if (AttachmentCard.Of(own.Value, began.Value) is not { } named)
        {
            return AttachmentFolder.OfLaunch(first.Id, card: null);
        }

        var held = await cards.Get(named, cancellationToken).ConfigureAwait(false);
        return held.IsError ? held.Error : AttachmentFolder.OfLaunch(first.Id, held.Value is null ? null : named);
    }

    private async ValueTask<Result<string?>> TriggerOf(LaunchRow launch, CancellationToken cancellationToken)
    {
        if (!WorkflowRunId.TryFrom(launch.Step?.Run, out var run))
        {
            return (string?)null;
        }

        var read = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : read.Value.Trigger;
    }
}
