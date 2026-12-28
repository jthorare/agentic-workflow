using System.Collections.Concurrent;

namespace Aw.Sindri.Infrastructure.Processes;

/// <summary>
/// The process ids of the tmux control clients this Sindri runs. Every reader of 'list-clients' leaves them out, so a terminal view never counts
/// as a person watching; anyone else's control client (iTerm2's) still does.
/// </summary>
internal static class OwnTmuxClients
{
    private static readonly ConcurrentDictionary<int, byte> _pids = new();

    public static void Add(int pid) => _pids[pid] = 0;

    public static void Remove(int pid) => _ = _pids.TryRemove(pid, out _);

    public static bool Has(int pid) => _pids.ContainsKey(pid);
}
