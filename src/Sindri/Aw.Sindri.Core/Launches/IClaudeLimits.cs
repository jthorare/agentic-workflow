using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Launches;

/// <summary>
/// Whether a Claude Code session with no launch stopped on its usage limit. A launched one's StopFailure hook marks it; a one-off session has no such hook, so
/// its transcript says so.
/// </summary>
public interface IClaudeLimits
{
    /// <summary>When the newest turn of the session's transcript ended on a usage or billing limit.</summary>
    /// <param name="session">The session's own id.</param>
    /// <returns>When, or null when it didn't, or no transcript can be read.</returns>
    public DateTimeOffset? LimitedAt(SessionId session);
}
