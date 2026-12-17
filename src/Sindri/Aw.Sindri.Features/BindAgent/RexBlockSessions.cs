using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.BindAgent;

/// <summary>Finds the live session a REX_BLOCK belongs to, for <see cref="BindAgentService"/> when the caller is a session Sindri did not launch.</summary>
/// <param name="fleet">The hook's state files.</param>
/// <param name="processes">The process table a state file's agent is looked up in.</param>
internal sealed class RexBlockSessions(IFleetStates fleet, IProcessTable processes)
{
    /// <summary>
    /// The one live session whose state file records <paramref name="block"/> as its REX_BLOCK. A file's state alone can't say live: only SessionEnd writes 'ended', Codex has no SessionEnd and a killed
    /// session writes nothing, so a dead session's file says 'idle' or 'working' until the prune takes it (up to 24 hours). Live is the collector's rule: the file's agent process still runs.
    /// Of the live files one process wrote, only the one with the newest event counts, so the block is refused as shared only when two or more processes record it.
    /// </summary>
    /// <param name="block">The REX_BLOCK the request carries.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The session, SND-AUTH-002 when none or several match, or the error of a read.</returns>
    public Result<SessionId> Find(string block, CancellationToken cancellationToken)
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
        var live = recorded.Where(f => f.AgentPid is { } pid && byPid.TryGetValue(pid, out var process) && SessionLiveness.Runs(f, process));
        // why: one process can own several files. '/new' in Codex starts a session in the same process and nothing ends the old one's file, so only the newest file is the session the process runs now.
        var mine = live.GroupBy(static f => (f.AgentPid, f.AgentStartTicks)).Select(static files => files.MaxBy(static f => f.At)!.Session).Distinct().ToList();
        return mine.Count switch
        {
            1 => mine[0],
            0 when recorded.Exists(static f => f.AgentPid is null) => BindAgentService.Refused("no live session records that REX_BLOCK: a state file names it but records no agent process, so it can't be told from a session that ended (fix: bind through the agent_bind tool of a session Sindri started, or retry after the agent's next hook event)"),
            0 => BindAgentService.Refused("no live session records that REX_BLOCK (fix: run this inside the Rex block your agent runs in)"),
            _ => BindAgentService.Refused("more than one live session records that REX_BLOCK, so none is yours alone"),
        };
    }

    private static bool RecordsBlock(FleetStateFile file, string block) => file.Env.TryGetValue("REX_BLOCK", out var recorded) && string.Equals(recorded, block, StringComparison.Ordinal);
}
