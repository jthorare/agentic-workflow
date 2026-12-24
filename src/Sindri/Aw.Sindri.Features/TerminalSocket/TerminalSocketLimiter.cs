namespace Aw.Sindri.Features.TerminalSocket;

/// <summary>
/// Server-side concurrency cap for simultaneous live terminal WebSocket streams (boards spec PR 12, raised to 12 for 2x4..3x4 multi-pane walls).
/// Each live socket acquires a slot before accepting the WebSocket upgrade and releases it on exit.
/// </summary>
// why: internal; Host's TerminalSocketEndpoint resolves it through InternalsVisibleTo
#pragma warning disable MA0182
internal sealed class TerminalSocketLimiter(int maxConcurrent = TerminalSocketLimiter.DefaultMaxConcurrent)
{
    /// <summary>Default maximum simultaneous live terminal WebSocket streams.</summary>
    internal const int DefaultMaxConcurrent = 12;

    private int _active;

    /// <summary>Maximum allowed concurrent streams.</summary>
    internal int MaxConcurrent { get; } = Math.Max(1, maxConcurrent);

    /// <summary>Current active stream count.</summary>
    internal int Active => Volatile.Read(ref _active);

    /// <summary>Attempts to claim one live terminal WebSocket slot; returns null when the cap is reached.</summary>
    /// <returns>A disposable lease that frees the slot on dispose, or null when full.</returns>
    internal IDisposable? TryAcquire()
    {
        while (true)
        {
            var current = Volatile.Read(ref _active);
            if (current >= MaxConcurrent)
            {
                return null;
            }

            if (Interlocked.CompareExchange(ref _active, current + 1, current) == current)
            {
                return new Lease(this);
            }
        }
    }

    private void Release() => Interlocked.Decrement(ref _active);

    private sealed class Lease(TerminalSocketLimiter owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Release();
            }
        }
    }
}
#pragma warning restore MA0182
