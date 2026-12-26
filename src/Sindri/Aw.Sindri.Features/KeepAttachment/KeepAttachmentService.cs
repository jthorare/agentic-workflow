using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.KeepAttachment;

/// <summary>
/// Stores a person's file where the agent it is meant for can read it.
/// Ported from Clawban, rust/apps/mac/src/screens/quick_task/files.rs at aba9edb. See NOTICE.md.
/// </summary>
internal sealed class KeepAttachmentService(ICallerContextAccessor callers, IBoardCards cards, IViewReader views, IWorkflowRunStore runs, IAttachmentStore store)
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
        return kept.IsError ? kept.Error : new KeepAttachmentResponse(kept.Value.Id, kept.Value.Path);
    }

    private async ValueTask<Result<string>> Owner(KeepAttachmentRequest request, CancellationToken cancellationToken)
    {
        if (request is { Card: not null, Session: not null })
        {
            return SindriErrors.InvalidInput.With("Name a card or a session, not both");
        }

        if (request.Card is { } named)
        {
            if (!BoardCardId.TryFrom(named, out var card))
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
        if (launches.Value.Where(l => LaunchReference.Names(l, ids)).MaxBy(static l => l.Sequence) is { } launch)
        {
            return await OfLaunch(launch, cancellationToken).ConfigureAwait(false);
        }

        var links = await views.List<SessionLinkRow>(ViewNames.SessionLinks, cancellationToken).ConfigureAwait(false);
        return links.IsError
            ? links.Error
            : links.Value.FirstOrDefault(l => string.Equals(l.Session.Value, id, StringComparison.Ordinal))?.Card is { } linked ? linked.Value : AttachmentFolder.NoCard;
    }

    private async ValueTask<Result<string>> OfLaunch(LaunchRow launch, CancellationToken cancellationToken)
    {
        if (!WorkflowRunId.TryFrom(launch.Step?.Run, out var run))
        {
            return AttachmentFolder.OfLaunch(launch.Id, card: null);
        }

        var read = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error : AttachmentFolder.OfLaunch(launch.Id, CardBoundRun.CardOf(read.Value.Trigger));
    }
}
