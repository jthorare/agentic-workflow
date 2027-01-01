using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.BindAgent;

/// <summary>
/// Ties the calling session to an issue, a PR or a card (boards spec D6): self-only. The session is never taken from the request. For a session Sindri launched it is the launch's own (the X-Sindri-Launch the caller middleware checked);
/// for any other caller it is the one live session whose fleet state file records the REX_BLOCK the request carries (zero or several: SND-AUTH-002 with the fix). <see cref="RexBlockSessions"/> decides which session is live:
/// the agent process the file names is in the process table with the same start ticks. A field the request leaves out keeps the link the session already has.
/// When binding by issue key with no explicit card, reuses an existing matching board card or auto-creates one in In Progress from the real tracker title.
/// Appends 'session.linked' as the caller's actor.
/// </summary>
[AwCommand(typeof(BindAgentValidator))]
internal sealed class BindAgentService(ICallerContextAccessor callers, BindAgentPeers peers, IViewReader views, HeldLease held, ILedgerStore ledger, EventFactory events)
    : IService<BindAgentRequest, BindAgentResponse>
{
    internal BindAgentService(ICallerContextAccessor callers, ILaunchViews launches, RexBlockSessions blocks, IViewReader views, HeldLease held, ILedgerStore ledger, EventFactory events)
        : this(callers, new BindAgentPeers(launches, blocks), views, held, ledger, events)
    {
    }

    public async ValueTask<Result<BindAgentResponse>> Handle(BindAgentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("agent_bind needs a caller");
        }

        var own = await OwnSession(request, caller, cancellationToken).ConfigureAwait(false);
        if (own.IsError)
        {
            return own.Error;
        }

        var links = await views.List<SessionLinkRow>(ViewNames.SessionLinks, cancellationToken).ConfigureAwait(false);
        if (links.IsError)
        {
            return links.Error;
        }

        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var linked = await ResolveLinkAsync(request, caller, own.Value, links.Value, cancellationToken).ConfigureAwait(false);
        var entry = events.Entry(EventTypes.SessionLinked, linked, $"{EventTypes.SessionLinked}:{own.Value.Value}:{caller.CommandId.Value}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : new BindAgentResponse(new CommandAccepted(caller.CommandId, appended.Value.Sequence), own.Value.Value, linked.IssueKey, linked.PrimaryPr, linked.Card?.Value);
    }

    private async ValueTask<SessionLinked> ResolveLinkAsync(BindAgentRequest request, CallerContext caller, SessionId session, IReadOnlyList<SessionLinkRow> links, CancellationToken cancellationToken)
    {
        var before = links.FirstOrDefault(l => l.Session == session);
        var linked = Linked(request, session, before);
        if (linked.Card is null && linked.IssueKey is { Length: > 0 } issueKey && peers.Cards is { } resolver)
        {
            var resolved = await resolver.ResolveOrCreateAsync(new BindCardLookup(caller, session, issueKey, linked.PrimaryPr, request.Title), cancellationToken).ConfigureAwait(false);
            if (resolved is { } cardId)
            {
                linked = linked with { Card = cardId };
            }
        }

        return linked;
    }

    /// <summary>The link after the bind: what the request names, else what the session already had.</summary>
    private static SessionLinked Linked(BindAgentRequest request, SessionId session, SessionLinkRow? before) =>
        new(session, before?.ProjectId, request.Issue ?? before?.IssueKey, request.Pr ?? before?.PrimaryPr, request.Card is { } card ? BoardCardId.From(card) : before?.Card);

    /// <summary>The caller's own session: its launch's, else the one whose state file holds the request's REX_BLOCK.</summary>
    private async ValueTask<Result<SessionId>> OwnSession(BindAgentRequest request, CallerContext caller, CancellationToken cancellationToken)
    {
        if (caller.Launch is { } launch)
        {
            var row = await peers.Launches.Get(launch, cancellationToken).ConfigureAwait(false);
            if (row.IsError)
            {
                return row.Error;
            }

            return row.Value?.ResumableId is { } known ? known : Refused("the launch you run in has no session id yet (fix: retry in a moment)");
        }

        return request.RexBlock is { } block
            ? peers.Blocks.Find(block, cancellationToken)
            : Refused("a session Sindri did not start names itself with the REX_BLOCK of its own environment (fix: sindri session bind --rex-block \"$REX_BLOCK\" ...)");
    }

    internal static Error Refused(string why) => SindriErrors.AuthRefused.With("agent_bind binds the calling session only: " + why);
}
