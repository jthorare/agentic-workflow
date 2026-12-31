using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Sessions;

/// <summary>
/// What each source last answered, so that a read that is late or fails takes nothing away (#6542). An answer about one process is kept under its pid and start ticks
/// and dropped when the process table no longer lists that pair, so a reused pid inherits nothing. An answer about no one process (a whole list) has no pid. There is
/// no age limit: whether a kept answer still applies is decided by this pass's process table, not by how old it is.
/// </summary>
internal sealed class LastAnswers
{
    private readonly Dictionary<(string Source, int Pid, long StartTicks), object?> _answers = [];
    private Dictionary<int, long> _started = [];

    /// <summary>Takes this pass's process table: what is kept about a process that isn't in it any more is forgotten.</summary>
    internal void Follow(IReadOnlyList<ProcessEntry> table)
    {
        _started = table.ToDictionary(static p => p.Pid, static p => p.StartTicks);
        foreach (var key in _answers.Keys.Where(k => k.Pid != 0 && !(_started.TryGetValue(k.Pid, out var ticks) && ticks == k.StartTicks)).ToList())
        {
            _ = _answers.Remove(key);
        }
    }

    /// <summary>The start ticks of a process of this pass, or null when the table doesn't list it.</summary>
    internal long? StartOf(int pid) => _started.TryGetValue(pid, out var ticks) ? ticks : null;

    internal void Keep<T>(string source, int? pid, T answer)
    {
        if (Key(source, pid) is { } key)
        {
            _answers[key] = answer;
        }
    }

    internal T? Find<T>(string source, int? pid) => Key(source, pid) is { } key && _answers.TryGetValue(key, out var answer) ? (T?)answer : default;

    private (string, int, long)? Key(string source, int? pid) =>
        pid is not { } p ? (source, 0, 0) : _started.TryGetValue(p, out var ticks) ? (source, p, ticks) : null;
}
