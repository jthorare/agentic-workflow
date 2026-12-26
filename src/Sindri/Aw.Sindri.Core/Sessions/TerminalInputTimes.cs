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
}
