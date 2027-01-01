namespace Aw.Sindri.Core.Reviews;

/// <summary>
/// Striped 32-slot keyed turn lock so concurrent presses or double-taps for the same review marker serialize their forge read-then-write
/// without allocating per-key locks that need eviction.
/// </summary>
public sealed class ReviewTurns
{
    private readonly SemaphoreSlim[] _slots = [.. Enumerable.Range(0, 32).Select(static _ => new SemaphoreSlim(1, 1))];

    /// <summary>Runs <paramref name="action"/> exclusively among callers sharing <paramref name="key"/>'s turn slot.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="key">The idempotency marker key.</param>
    /// <param name="action">The serialized work to run.</param>
    /// <param name="cancellationToken">Cancels waiting for the turn slot.</param>
    /// <returns>The value returned by <paramref name="action"/>.</returns>
    public async ValueTask<T> Run<T>(string key, Func<ValueTask<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(action);
        var turn = _slots[(uint)string.GetHashCode(key, StringComparison.Ordinal) % _slots.Length];
        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await action().ConfigureAwait(false);
        }
        finally
        {
            _ = turn.Release();
        }
    }
}
