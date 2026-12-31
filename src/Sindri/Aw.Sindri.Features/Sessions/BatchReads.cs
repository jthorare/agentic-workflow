using System.Runtime.CompilerServices;

namespace Aw.Sindri.Features.Sessions;

/// <summary>
/// The running read of each source that asks about many processes at once. It outlives the pass that began it: on a busy Mac no lsof ends inside its share of a
/// pass, so one that was dropped and begun again would never answer.
/// </summary>
internal sealed class BatchReads
{
    private readonly Dictionary<string, Running> _running = new(StringComparer.Ordinal);

    /// <summary>The reads that go on (tests).</summary>
    internal IEnumerable<Task> Tasks => _running.Values.Select(static r => r.Task);

    internal Running? Find(string name) => _running.GetValueOrDefault(name);

    internal void Forget(string name) => _ = _running.Remove(name);

    /// <summary>Begins a read.</summary>
    /// <param name="name">The source.</param>
    /// <param name="asked">The processes, each with its start ticks: an answer counts only for the same process.</param>
    /// <param name="read">The read.</param>
    /// <param name="shutdown">Ends it with the host.</param>
    internal Task Begin<T>(string name, IReadOnlyDictionary<int, long> asked, Func<IReadOnlyCollection<int>, CancellationToken, IReadOnlyDictionary<int, T>?> read, CancellationToken shutdown)
    {
        var answer = new StrongBox<(bool Ok, object? Value)>();
        var task = Task.Run(() => answer.Value = SourcePass.Try(token => read([.. asked.Keys], token), shutdown), CancellationToken.None);
        _running[name] = new Running(asked, task, answer);
        return task;
    }

    /// <summary>One read that was begun; <paramref name="Answer"/> has its answer once <paramref name="Task"/> is done.</summary>
    internal sealed record Running(IReadOnlyDictionary<int, long> Asked, Task Task, StrongBox<(bool Ok, object? Value)> Answer);
}
