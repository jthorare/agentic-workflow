using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Gateway;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Infrastructure.Gateway;

/// <summary>
/// The gateway's tokens in memory: 256 random bits per token, base64url, and only the SHA-256 of it kept. A lookup hashes the presented text, so a timing difference leaks nothing about a live token.
/// Expired entries are dropped on every mint and on a lookup that hits one; at most <see cref="MaxLive"/> tokens are live, the oldest going first.
/// </summary>
/// <param name="clock">The time source.</param>
internal sealed class InMemoryGatewayTokens(TimeProvider clock) : IGatewayTokens
{
    /// <summary>The most tokens live at once.</summary>
    internal const int MaxLive = 256;

    private readonly ConcurrentDictionary<string, (RepoName Repo, DateTimeOffset ExpiresAt)> _live = new(StringComparer.Ordinal);

    public GatewayGrant Mint(RepoName repo, TimeSpan lifetime)
    {
        var now = clock.GetUtcNow();
        Sweep(now);
        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var expires = now + lifetime;
        _live[Hash(token)] = (repo, expires);
        while (_live.Count > MaxLive && _live.MinBy(static e => e.Value.ExpiresAt) is { Key: { } oldest })
        {
            _ = _live.TryRemove(oldest, out _);
        }

        return new GatewayGrant(token, expires);
    }

    public RepoName? Resolve(string? presented)
    {
        if (string.IsNullOrEmpty(presented) || presented.Length > 128)
        {
            return null;
        }

        var key = Hash(presented);
        if (!_live.TryGetValue(key, out var entry))
        {
            return null;
        }

        if (entry.ExpiresAt > clock.GetUtcNow())
        {
            return entry.Repo;
        }

        _ = _live.TryRemove(key, out _);
        return null;
    }

    private void Sweep(DateTimeOffset now)
    {
        foreach (var (key, entry) in _live)
        {
            if (entry.ExpiresAt <= now)
            {
                _ = _live.TryRemove(key, out _);
            }
        }
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
