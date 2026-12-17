using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.BindAgent;

/// <summary>
/// Ties the calling session to an issue, a PR or a card (boards spec D6): self-only. The session is never taken from the request. For a session Sindri launched it is the launch's own (the X-Sindri-Launch the caller middleware checked);
/// for any other caller it is the one live session whose fleet state file records the REX_BLOCK the request carries (zero or several: SND-AUTH-002 with the fix). Live is the collector's rule
/// (<see cref="SessionLiveness.Runs"/>): the agent process the file names is in the process table with the same start ticks. A field the request leaves out keeps the link the session already has.
/// Appends 'session.linked' as the caller's actor.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="launches">Finds a launched session's id.</param>
/// <param name="fleet">The hook's state files, for a session Sindri did not launch.</param>
/// <param name="processes">The process table a state file's agent is looked up in.</param>
/// <param name="views">The session links the new one merges into.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="ledger">Appends 'session.linked'.</param>
/// <param name="events">Builds the entry.</param>
internal sealed class BindAgentService(ICallerContextAccessor callers, ILaunchViews launches, IFleetStates fleet, IProcessTable processes, IViewReader views, HeldLease held, ILedgerStore ledger, EventFactory events)
    : IService<BindAgentRequest, BindAgentResponse>
{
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

        var session = own.Value;
        var before = links.Value.FirstOrDefault(l => l.Session == session);
        var linked = Linked(request, session, before);
        var entry = events.Entry(EventTypes.SessionLinked, linked, $"{EventTypes.SessionLinked}:{session.Value}:{caller.CommandId.Value}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : new BindAgentResponse(new CommandAccepted(caller.CommandId, appended.Value.Sequence), session.Value, linked.IssueKey, linked.PrimaryPr, linked.Card?.Value);
    }

    /// <summary>The link after the bind: what the request names, else what the session already had.</summary>
    private static SessionLinked Linked(BindAgentRequest request, SessionId session, SessionLinkRow? before) =>
        new(session, before?.ProjectId, request.Issue ?? before?.IssueKey, request.Pr ?? before?.PrimaryPr, request.Card is { } card ? BoardCardId.From(card) : before?.Card);

    /// <summary>The caller's own session: its launch's, else the one whose state file holds the request's REX_BLOCK.</summary>
    private async ValueTask<Result<SessionId>> OwnSession(BindAgentRequest request, CallerContext caller, CancellationToken cancellationToken)
    {
        if (caller.Launch is { } launch)
        {
            var row = await launches.Get(launch, cancellationToken).ConfigureAwait(false);
            if (row.IsError)
            {
                return row.Error;
            }

            return row.Value?.ResumableId is { } known ? known : Refused("the launch you run in has no session id yet (fix: retry in a moment)");
        }

        return request.RexBlock is { } block
            ? ByRexBlock(block, cancellationToken)
            : Refused("a session Sindri did not start names itself with the REX_BLOCK of its own environment (fix: sindri session bind --rex-block \"$REX_BLOCK\" ...)");
    }

    /// <summary>
    /// The one live session whose state file records <paramref name="block"/> as its REX_BLOCK. A file's state alone can't say live: only SessionEnd writes 'ended', Codex has no SessionEnd and a killed
    /// session writes nothing, so a dead session's file says 'idle' or 'working' until the prune takes it (up to 24 hours). Live is the collector's rule: the file's agent process still runs.
    /// </summary>
    private Result<SessionId> ByRexBlock(string block, CancellationToken cancellationToken)
    {
        var states = fleet.Read(cancellationToken);
        if (states.IsError)
        {
            return states.Error;
        }

        var table = processes.Read(cancellationToken);
        if (table.IsError)
        {
            return table.Error;
        }

        var byPid = table.Value.ToDictionary(static p => p.Pid);
        var recorded = states.Value.Where(f => f.State != HookState.Ended && RecordsBlock(f, block)).ToList();
        // why: a file with no agent pid (the hook found no agent among its 8 ancestors) is NOT live here. Nothing tells it from a dead session's file, and counting it would bring back both failures:
        // a dead one blocks every bind in its block ("more than one") or takes the links itself. The cost is a refusal that says why, and the session can still bind once its hook records the pid.
        var mine = recorded.Where(f => f.AgentPid is { } pid && byPid.TryGetValue(pid, out var process) && SessionLiveness.Runs(f, process)).Select(static f => f.Session).Distinct().ToList();
        return mine.Count switch
        {
            1 => mine[0],
            0 when recorded.Exists(static f => f.AgentPid is null) => Refused("no live session records that REX_BLOCK: a state file names it but records no agent process, so it can't be told from a session that ended (fix: bind through the agent_bind tool of a session Sindri started, or retry after the agent's next hook event)"),
            0 => Refused("no live session records that REX_BLOCK (fix: run this inside the Rex block your agent runs in)"),
            _ => Refused("more than one live session records that REX_BLOCK, so none is yours alone"),
        };
    }

    private static bool RecordsBlock(FleetStateFile file, string block) => file.Env.TryGetValue("REX_BLOCK", out var recorded) && string.Equals(recorded, block, StringComparison.Ordinal);

    private static Error Refused(string why) => SindriErrors.AuthRefused.With("agent_bind binds the calling session only: " + why);
}
