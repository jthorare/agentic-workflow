using System.Collections.Concurrent;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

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

    /// <summary>When something was last typed into a launch's session, under either of its two names: a terminal opened by the launch's session name records that name.</summary>
    /// <param name="seen">The session by the agent's own id.</param>
    /// <param name="launch">The launch.</param>
    /// <returns>The later of the two times, or null.</returns>
    public DateTimeOffset? At(SessionRef seen, LaunchId launch) =>
        new[] { At(seen), At(new SessionRef(seen.Provider, SessionId.From(LaunchSessionName.For(launch)))) }.Max();
}
