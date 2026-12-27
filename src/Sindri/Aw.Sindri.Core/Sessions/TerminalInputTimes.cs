using System.Collections.Concurrent;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Sessions;

/// <summary>When a person last typed into each session through Sindri's own terminal. One per process; it keeps times only, never a key.</summary>
/// <param name="time">The time.</param>
public sealed class TerminalInputTimes(TimeProvider time)
{
    private readonly ConcurrentDictionary<SessionRef, DateTimeOffset> _at = new();
    private readonly ConcurrentDictionary<SessionRef, int> _open = new();
    private readonly DateTimeOffset _since = time.GetUtcNow();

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
    /// <returns>The later of the two times; with neither, when this process began, since the times are only in memory and a person may have typed right before.</returns>
    public DateTimeOffset? At(SessionRef seen, LaunchId launch) => Keys(seen, launch) ?? _since;

    /// <summary>Says that a person has the session's terminal open until the result is disposed.</summary>
    /// <param name="session">The session.</param>
    /// <returns>Closes it again.</returns>
    public IDisposable Watch(SessionRef session)
    {
        _ = _open.AddOrUpdate(session, 1, static (_, open) => open + 1);
        return new Closing(() => _ = _open.AddOrUpdate(session, 0, static (_, open) => open - 1));
    }

    /// <summary>Whether a terminal of the app or the phone is open on the session.</summary>
    /// <param name="session">The session.</param>
    /// <returns>True when one is.</returns>
    public bool Watched(SessionRef session) => _open.TryGetValue(session, out var open) && open > 0;

    /// <summary>Whether an open terminal still keeps the session: less than <paramref name="atLeast"/> passed since the later of its turn's end and the last key.</summary>
    /// <param name="session">The session by the agent's own id.</param>
    /// <param name="launch">Its launch.</param>
    /// <param name="turnEnded">When its last turn ended, or null.</param>
    /// <param name="atLeast">How long it is kept.</param>
    /// <returns>True when it is kept.</returns>
    public bool Keeps(SessionRef session, LaunchId launch, DateTimeOffset? turnEnded, TimeSpan atLeast)
    {
        if (!Watched(session) && !Watched(Named(session, launch)))
        {
            return false;
        }

        // why: with no turn and no key there is no time to count from, so the open terminal alone keeps it
        var typed = Keys(session, launch);
        if (turnEnded is null && typed is null)
        {
            return true;
        }

        var last = new[] { turnEnded, typed ?? _since }.Max();
        return time.GetUtcNow() - last < atLeast;
    }

    private static SessionRef Named(SessionRef session, LaunchId launch) => new(session.Provider, SessionId.From(LaunchSessionName.For(launch)));

    private DateTimeOffset? Keys(SessionRef seen, LaunchId launch) => new[] { At(seen), At(Named(seen, launch)) }.Max();

    // why: a second dispose must not close another viewer's terminal
    private sealed class Closing(Action close) : IDisposable
    {
        private Action? _close = close;

        public void Dispose() => Interlocked.Exchange(ref _close, value: null)?.Invoke();
    }
}
