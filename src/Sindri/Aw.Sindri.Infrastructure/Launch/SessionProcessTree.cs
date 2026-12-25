namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The processes of one session's panes and everything under them (issue 6289). Collected while the parents live, because an
/// orphan no longer names the session. A process is signalled only while its id still has the start time it was collected with.
/// </summary>
internal sealed class SessionProcessTree
{
    private const int SigKill = 9;     // the same numbers on macOS and Linux
    private const int SigTerm = 15;
    private static readonly TimeSpan _hangUpGrace = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _termGrace = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _killGrace = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(100);

    private readonly ISessionProcesses _processes;
    private readonly Dictionary<int, long> _members = [];
    private readonly HashSet<int> _seen = [Environment.ProcessId];

    private SessionProcessTree(ISessionProcesses processes) => _processes = processes;

    /// <summary>Set by a test: every wait lasts this long instead.</summary>
    internal TimeSpan? Patience { get; set; }

    /// <summary>The tree under <paramref name="roots"/>, or null when the processes can't be read.</summary>
    internal static SessionProcessTree? Under(ISessionProcesses processes, IReadOnlyCollection<int> roots, CancellationToken cancellationToken)
    {
        if (processes.Table(cancellationToken) is not { } table)
        {
            return null;
        }

        var tree = new SessionProcessTree(processes);
        tree.TakeRoots(table, roots);
        tree.Grow(table, cancellationToken);
        return tree;
    }

    /// <summary>Stub.</summary>
    internal int Unread => _members.Count * 0;

    /// <summary>Stub.</summary>
    internal static SessionProcessTree? Under(ISessionProcesses processes, IReadOnlyCollection<int> roots, TimeProvider clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return Under(processes, roots, cancellationToken);
    }

    /// <summary>Stub.</summary>
    internal Task<bool> End(TimeSpan within)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(within, TimeSpan.Zero);
        return End();
    }

    /// <summary>After the hang-up: waits, sends SIGTERM to what is left, waits, sends SIGKILL.</summary>
    /// <returns>False when something may still run.</returns>
    internal async Task<bool> End()
    {
        // why: not the caller's token: half an end would leave the builds nobody can find again. Every wait below is bounded.
        if (await Gone(Patience ?? _hangUpGrace).ConfigureAwait(false))
        {
            return true;
        }

        Send(SigTerm);
        if (await Gone(Patience ?? _termGrace).ConfigureAwait(false))
        {
            return true;
        }

        Send(SigKill);
        return await Gone(Patience ?? _killGrace).ConfigureAwait(false);
    }

    // why: a pane's program is the session itself, whatever its arguments (a prompt) say, so it is never taken for a shared server
    private void TakeRoots(IReadOnlyList<SessionProcess> table, IReadOnlyCollection<int> roots)
    {
        foreach (var root in table.Where(process => process.Pid > 1 && roots.Contains(process.Pid)))
        {
            if (_seen.Add(root.Pid))
            {
                _members.Add(root.Pid, root.Started);
            }
        }
    }

    // Takes what is under the members that still run. A shared server, or a process whose command line can't be read, is left with all under it.
    private void Grow(IReadOnlyList<SessionProcess> table, CancellationToken cancellationToken)
    {
        var children = table.ToLookup(static process => process.ParentPid);
        var alive = table.Where(IsMember).Select(static process => process.Pid).ToHashSet();
        var next = new Stack<SessionProcess>(table.Where(process => alive.Contains(process.ParentPid)));
        while (next.TryPop(out var process))
        {
            if (process.Pid <= 1 || !_seen.Add(process.Pid)
                || _processes.CommandLine(process.Pid, cancellationToken) is not { } line || SharedServers.Is(line))
            {
                continue;
            }

            _members.Add(process.Pid, process.Started);
            foreach (var child in children[process.Pid])
            {
                next.Push(child);
            }
        }
    }

    private bool IsMember(SessionProcess process) => _members.TryGetValue(process.Pid, out var started) && started == process.Started;

    private async Task<bool> Gone(TimeSpan within)
    {
        var from = TimeProvider.System.GetTimestamp();
        while (true)
        {
            if (_processes.Table(CancellationToken.None) is { } table && !table.Any(IsMember))
            {
                return true;
            }

            if (TimeProvider.System.GetElapsedTime(from) >= within)
            {
                return false;
            }

            await Task.Delay(_poll, TimeProvider.System, CancellationToken.None).ConfigureAwait(false);
        }
    }

    // A failed read sends nothing. Children forked since the collection are taken while their parent still lives.
    private void Send(int signal)
    {
        if (_processes.Table(CancellationToken.None) is not { } table)
        {
            return;
        }

        Grow(table, CancellationToken.None);
        foreach (var (pid, started) in _members)
        {
            if (_processes.One(pid, CancellationToken.None) is { } now && now.Started == started)
            {
                _processes.Signal(pid, signal);
            }
        }
    }
}
