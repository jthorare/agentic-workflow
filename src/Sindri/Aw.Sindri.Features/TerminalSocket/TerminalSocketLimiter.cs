using System.Collections.Concurrent;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.TerminalSocket;

/// <summary>
/// Server-side concurrency cap for simultaneous live terminal WebSocket streams (boards spec PR 12, raised to 12 for 2x4..3x4 multi-pane walls).
/// Each live socket takes a slot after its hello and gives it up on exit, or as soon as its client has ended while what it heard is still typed.
/// As many such finishing sockets as live ones may be, so reopening during a stall cannot pile them up without limit; above that one keeps its slot.
/// It also holds what the sockets of one session share: the turn to type.
/// </summary>
// why: internal; Host's TerminalSocketEndpoint resolves it through InternalsVisibleTo
#pragma warning disable MA0182
internal sealed class TerminalSocketLimiter(int maxConcurrent = TerminalSocketLimiter.DefaultMaxConcurrent)
{
    /// <summary>Default maximum simultaneous live terminal WebSocket streams.</summary>
    internal const int DefaultMaxConcurrent = 12;

    private int _active;
    private int _finishing;
    private readonly ConcurrentDictionary<SessionRef, SemaphoreSlim> _turns = new();

    /// <summary>Maximum allowed concurrent streams.</summary>
    internal int MaxConcurrent { get; } = Math.Max(1, maxConcurrent);

    /// <summary>Current active stream count.</summary>
    internal int Active => Volatile.Read(ref _active);

    /// <summary>Sockets whose client has ended and that no longer hold a live slot.</summary>
    internal int Finishing => Volatile.Read(ref _finishing);

    /// <summary>Attempts to claim one live terminal WebSocket slot; returns null when the cap is reached.</summary>
    /// <returns>A disposable lease that frees the slot on dispose, or null when full.</returns>
    internal Lease? TryAcquire()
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

    /// <summary>The turn the views of one session take to type.</summary>
    /// <param name="session">The session.</param>
    /// <returns>The same semaphore for the same session.</returns>
    internal SemaphoreSlim Turn(SessionRef session) => _turns.GetOrAdd(session, static _ => new SemaphoreSlim(1, 1));

    /// <summary>One socket's slot.</summary>
    internal sealed class Lease(TerminalSocketLimiter owner) : IDisposable
    {
        private readonly Lock _gate = new();
        private bool _finishing;
        private bool _disposed;

        /// <summary>The client has ended: the live slot is free at once, unless too many are finishing already.</summary>
        public void Finish()
        {
            lock (_gate)
            {
                if (_disposed || _finishing || !owner.TryFinish())
                {
                    return;
                }

                _finishing = true;
                _ = Interlocked.Decrement(ref owner._active);
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _ = Interlocked.Decrement(ref _finishing ? ref owner._finishing : ref owner._active);
            }
        }
    }

    // why: finishing sockets still hold a pane and up to HeardMessages' bound of text
    private bool TryFinish()
    {
        if (Interlocked.Increment(ref _finishing) <= MaxConcurrent)
        {
            return true;
        }

        _ = Interlocked.Decrement(ref _finishing);
        return false;
    }
}
#pragma warning restore MA0182
