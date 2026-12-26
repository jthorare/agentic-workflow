#pragma warning disable CA1822, IDE0060 // red stub
using System.Collections.Concurrent;

namespace Aw.Sindri.Core.Sessions;

/// <summary>When a person last typed into each session through Sindri's own terminal. One per process; it keeps times only, never a key.</summary>
/// <param name="time">The time.</param>
public sealed class TerminalInputTimes(TimeProvider time)
{
    private readonly ConcurrentDictionary<SessionRef, DateTimeOffset> _at = new();

    /// <summary>Records that something was typed now.</summary>
    /// <param name="session">The session.</param>
    public void Typed(SessionRef session) => _at[session] = time.GetUtcNow();

    /// <summary>When something was last typed.</summary>
    /// <param name="session">The session.</param>
    /// <returns>The time, or null when nothing was typed.</returns>
    public DateTimeOffset? At(SessionRef session) => _at.TryGetValue(session, out var at) ? at : null;

    /// <summary>Says that a person has the session's terminal open until the result is disposed.</summary>
    /// <param name="session">The session.</param>
    /// <returns>Closes it again.</returns>
    public IDisposable Watch(SessionRef session) => new Closing(() => _ = session);

    /// <summary>Whether a terminal of the app or the phone is open on the session.</summary>
    /// <param name="session">The session.</param>
    /// <returns>True when one is.</returns>
    public bool Watched(SessionRef session) => false;

    /// <summary>Whether an open terminal still keeps the session: less than <paramref name="atLeast"/> passed since the later of its turn's end and the last key.</summary>
    /// <param name="session">The session.</param>
    /// <param name="turnEnded">When its last turn ended, or null.</param>
    /// <param name="atLeast">How long it is kept.</param>
    /// <returns>True when it is kept.</returns>
    public bool Keeps(SessionRef session, DateTimeOffset? turnEnded, TimeSpan atLeast) => false;

    private sealed class Closing(Action close) : IDisposable
    {
        public void Dispose() => close();
    }
}
