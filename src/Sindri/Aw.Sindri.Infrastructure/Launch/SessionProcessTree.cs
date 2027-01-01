using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The processes of one session's panes and everything under them, and those whose parent already ended but that were started with
/// the session's launch id in their environment (issue 6289). A process is signalled only while its id still has the start time it was collected with.
/// </summary>
internal sealed partial class SessionProcessTree
{
    private const int SigKill = 9;     // the same numbers on macOS and Linux
    private const int SigTerm = 15;
    private static readonly TimeSpan _termAt = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _killAt = TimeSpan.FromSeconds(5);
    // why: a pane's program is 'sindri session wrap', which gives its agent 5 s after the hang-up and only then reports the exit
    private static readonly TimeSpan _rootKillAt = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan _full = TimeSpan.FromSeconds(9);
    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(100);
    // why: each signal pass gets its own read budget, so slow waits before it can't cancel SIGKILL and leave a SIGTERM-ignoring process running
    private static readonly TimeSpan _sendBudget = TimeSpan.FromSeconds(5);

    private readonly ISessionProcesses _processes;
    private readonly TimeProvider _clock;
    private readonly LaunchId? _launch;
    private readonly HashSet<int> _roots = [];
    private readonly Dictionary<int, long> _members = [];
    private readonly Dictionary<int, long> _unread = [];
    private readonly HashSet<int> _seen = [Environment.ProcessId];
    private IReadOnlyList<SessionProcess> _last = [];

    private SessionProcessTree(ISessionProcesses processes, LaunchId? launch, TimeProvider clock)
    {
        _processes = processes;
        _launch = launch;
        _clock = clock;
    }

    /// <summary>How many processes still running were left because their command line could not be read.</summary>
    internal int Unread => _last.Count(process => _unread.TryGetValue(process.Pid, out var started) && started == process.Started);

    /// <summary>Whether nothing was found.</summary>
    internal bool IsEmpty => _members.Count == 0 && _unread.Count == 0;

    /// <summary>The tree under <paramref name="roots"/> and what else <paramref name="launch"/> started, or null when the processes can't be read.</summary>
    internal static SessionProcessTree? Under(ISessionProcesses processes, IReadOnlyCollection<int> roots, LaunchId? launch, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (processes.Table(cancellationToken) is not { } table)
        {
            return null;
        }

        var tree = new SessionProcessTree(processes, launch, clock) { _last = table };
        tree.TakeRoots(table, roots);
        tree.Grow(table, cancellationToken);
        _ = tree.TakeOrphans(table, cancellationToken);
        return tree;
    }

    /// <summary>
    /// After the hang-up: SIGTERM to what is left, then SIGKILL, the panes' own programs last. A short
    /// <paramref name="within"/> shortens every wait by the same share. It takes no caller's token: half an end would leave the
    /// builds nobody can find again.
    /// </summary>
    /// <returns>False when something may still run.</returns>
    internal async Task<bool> End(TimeSpan within)
    {
        var span = within < _full ? within : _full;
        var share = span / _full;
        var from = _clock.GetTimestamp();
        using var limit = new CancellationTokenSource(span, _clock);   // bounds the waits
        var (done, table) = await Gone(from, _termAt * share, limit.Token).ConfigureAwait(false);
        if (done)
        {
            return true;
        }

        Send(SigTerm, rootsToo: true, table);
        (done, table) = await Gone(from, _killAt * share, limit.Token).ConfigureAwait(false);
        if (done)
        {
            return true;
        }

        Send(SigKill, rootsToo: false, table);
        (done, table) = await Gone(from, _rootKillAt * share, limit.Token).ConfigureAwait(false);
        if (done)
        {
            return true;
        }

        Send(SigKill, rootsToo: true, table);
        (done, _) = await Gone(from, span, limit.Token).ConfigureAwait(false);
        if (done)
        {
            return true;
        }

        using var check = new CancellationTokenSource(_sendBudget, _clock);
        return IsAllGone(_processes.Table(check.Token), check.Token);
    }

    // why: a pane's program is the session itself, whatever its arguments (a prompt) say, so it is never taken for a shared server
    private void TakeRoots(IReadOnlyList<SessionProcess> table, IReadOnlyCollection<int> roots)
    {
        foreach (var root in table.Where(process => process.Pid > 1 && roots.Contains(process.Pid)))
        {
            if (_seen.Add(root.Pid))
            {
                _members.Add(root.Pid, root.Started);
                _ = _roots.Add(root.Pid);
            }
        }
    }

    // Takes what is under the members that still run. A shared server is left with all under it.
    private void Grow(IReadOnlyList<SessionProcess> table, CancellationToken cancellationToken)
    {
        var children = table.ToLookup(static process => process.ParentPid);
        var alive = table.Where(IsMember).Select(static process => process.Pid).ToHashSet();
        var next = new Stack<SessionProcess>(table.Where(process => alive.Contains(process.ParentPid)));
        while (next.TryPop(out var process))
        {
            if (!Take(process, cancellationToken))
            {
                continue;
            }

            foreach (var child in children[process.Pid])
            {
                next.Push(child);
            }
        }
    }

    // why: a process whose command line can't be read is not marked as seen, so a later pass asks again; until then it is counted
    private bool Take(SessionProcess process, CancellationToken cancellationToken)
    {
        if (process.Pid <= 1 || _seen.Contains(process.Pid))
        {
            return false;
        }

        if (cancellationToken.IsCancellationRequested || _processes.CommandLine(process.Pid, cancellationToken) is not { } line)
        {
            _unread[process.Pid] = process.Started;
            return false;
        }

        _ = _seen.Add(process.Pid);
        _ = _unread.Remove(process.Pid);
        if (SharedServers.Is(line))
        {
            return false;
        }

        _members.Add(process.Pid, process.Started);
        return true;
    }

    private bool IsMember(SessionProcess process) => _members.TryGetValue(process.Pid, out var started) && started == process.Started;

    // Waits until no member runs, at most until 'until' after 'from'. Returns the last table read so Send need not read it again back-to-back.
    private async Task<(bool Done, IReadOnlyList<SessionProcess>? Table)> Gone(long from, TimeSpan until, CancellationToken limit)
    {
        IReadOnlyList<SessionProcess>? latest = null;
        while (_clock.GetElapsedTime(from) < until && !limit.IsCancellationRequested)
        {
            latest = _processes.Table(limit);
            if (IsAllGone(latest, limit))
            {
                return (true, latest);
            }

            if (_clock.GetElapsedTime(from) >= until || limit.IsCancellationRequested)
            {
                return (false, latest);
            }

            await Task.Delay(_poll, _clock, CancellationToken.None).ConfigureAwait(false);
        }

        return (false, latest);
    }

    private bool IsAllGone(IReadOnlyList<SessionProcess>? table, CancellationToken cancellationToken)
    {
        if (table is null)
        {
            return false;
        }

        _last = table;
        // why: a command can lose its parent while the session ends, so the environment is asked once more before the end is called done
        return !table.Any(IsMember) && !TakeOrphans(table, cancellationToken);
    }

    // A failed read sends nothing. Children forked since the collection are taken while their parent still lives.
    private void Send(int signal, bool rootsToo, IReadOnlyList<SessionProcess>? knownTable)
    {
        var table = knownTable ?? ReadTable();
        if (table is null)
        {
            return;
        }

        using var read = new CancellationTokenSource(_sendBudget, _clock);
        _last = table;
        Grow(table, read.Token);
        SessionProcess[] known = [.. table.Where(IsMember)];
        SendTo(known, signal, rootsToo, read.Token);

        // why: after what is known, so a slow look for orphans can't use up the time to end the rest
        if (TakeOrphans(table, read.Token))
        {
            SendTo(table.Where(IsMember).Except(known), signal, rootsToo, read.Token);
        }
    }

    private IReadOnlyList<SessionProcess>? ReadTable()
    {
        using var read = new CancellationTokenSource(_sendBudget, _clock);
        return _processes.Table(read.Token);
    }

    private void SendTo(IEnumerable<SessionProcess> members, int signal, bool rootsToo, CancellationToken limit)
    {
        foreach (var member in members.Where(process => rootsToo || !_roots.Contains(process.Pid)))
        {
            if (_processes.One(member.Pid, limit) is { } now && now.Started == member.Started)
            {
                _processes.Signal(member.Pid, signal);
            }
        }
    }
}
