using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Aw.Sindri.Host.Executor;

/// <summary>
/// The bearers in use, each bound to one session and so to one repo. They live in memory only: a restart of serve drops them all,
/// and closing a session drops its own.
/// </summary>
/// <param name="clock">The clock expiry is read from.</param>
internal sealed class ExecutorSessions(TimeProvider clock)
{
    private static readonly TimeSpan _life = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _renewBefore = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<string, ExecutorSession> _byBearer = new(StringComparer.Ordinal);

    /// <summary>The session's bearer: the current one while it has time left, else a new one and the old one stops working.</summary>
    internal string Authorize(ExecutorSession session)
    {
        var now = clock.GetUtcNow();
        if (session.Bearer is { } current && session.Expires - now > _renewBefore)
        {
            return current;
        }

        Close(session);
        var issued = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        (session.Bearer, session.Expires) = (issued, now + _life);
        _byBearer[issued] = session;
        return issued;
    }

    /// <summary>The repo <paramref name="bearer"/> is bound to; null when it is unknown or expired.</summary>
    internal string? RepoOf(string bearer) =>
        _byBearer.TryGetValue(bearer, out var session) && session.Expires > clock.GetUtcNow() ? session.Repo : null;

    internal void Close(ExecutorSession session)
    {
        if (session.Bearer is { } current)
        {
            _ = _byBearer.TryRemove(current, out _);
            session.Bearer = null;
        }
    }
}
