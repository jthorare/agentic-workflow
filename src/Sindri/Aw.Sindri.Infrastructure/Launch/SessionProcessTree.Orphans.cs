namespace Aw.Sindri.Infrastructure.Launch;

// What the launch started and no living parent leads to any more: a shell that ended, or one that put its command in the background.
internal sealed partial class SessionProcessTree
{
    // why: 'session wrap' gives it to the agent, every launch sets its own, and 'sindri serve' hands an inherited one to no child
    private const string LaunchVariable = "AW_SINDRI_LAUNCH";

    /// <summary>Whether the last look for orphans could not read the environments, so some may still run.</summary>
    internal bool OrphansUnknown { get; private set; }

    // Takes the launch's commands that are not members yet, with what is under them. False when there are none to take.
    // The ids are read after the table: a process that got a reused id since then has another start time and is never signalled.
    private bool TakeOrphans(IReadOnlyList<SessionProcess> table, CancellationToken cancellationToken)
    {
        if (_launch is not { } launch)
        {
            return false;
        }

        var started = _processes.StartedWith(LaunchVariable, launch.Value, cancellationToken);
        OrphansUnknown = started is null;
        if (started is not { Count: > 0 })
        {
            return false;
        }

        var byId = table.ToDictionary(static process => process.Pid);
        var taken = false;
        foreach (var process in table.Where(process => started.Contains(process.Pid) && !_seen.Contains(process.Pid)))
        {
            taken |= AgentsOwn(process, byId, cancellationToken) && Take(process, cancellationToken);
        }

        if (taken)
        {
            Grow(table, cancellationToken);
        }

        return taken;
    }

    // Whether the process and each one above it is a command of the agent's: an editor or a server hands the launch id to what it starts for others.
    // One whose command line can't be read is left and counted.
    private bool AgentsOwn(SessionProcess process, Dictionary<int, SessionProcess> byId, CancellationToken cancellationToken)
    {
        _ = _unread.Remove(process.Pid);
        HashSet<int> climbed = [];
        var at = process;
        while (climbed.Add(at.Pid) && !IsMember(at))
        {
            if (at.Pid == Environment.ProcessId)
            {
                return false;
            }

            if (_processes.CommandLine(at.Pid, cancellationToken) is not { } line)
            {
                _unread[process.Pid] = process.Started;
                return false;
            }

            if (at.Pid != process.Pid && CommandWork.TakesOrphans(line))
            {
                return true;
            }

            if (!CommandWork.Is(line))
            {
                return false;
            }

            if (at.ParentPid <= 1)
            {
                return true;
            }

            // why: a parent that is not in the table is another user's, or ended just now: the command is left
            if (!byId.TryGetValue(at.ParentPid, out at))
            {
                return false;
            }
        }

        return true;
    }
}
