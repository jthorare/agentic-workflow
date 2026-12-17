using System.Text.Json;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>An HTTP answer that wasn't a transport failure, a 401, a rate limit or a 5xx: the status, the parsed body and the next page.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Body">The JSON body, or a null-kind element when there was none.</param>
/// <param name="Next">The next page's URL from the Link header.</param>
/// <param name="Raw">The body's bytes when a raw (non-JSON) answer was asked for and given; otherwise null.</param>
/// <param name="RetryAfter">How long the forge asked to wait, on a strict reply that was rate limited; otherwise null.</param>
/// <param name="BadNext">Whether the Link header named a next page that is not an absolute URL.</param>
/// <param name="Malformed">Whether the body was present but not JSON.</param>
internal sealed record GitHubReply(int Status, JsonElement Body, Uri? Next, byte[]? Raw = null, TimeSpan? RetryAfter = null, bool BadNext = false, bool Malformed = false)
{
    internal bool Ok => Status is >= 200 and < 300;

    /// <summary>Whether a strict reply says the forge is throttling (429, or a 403 with Retry-After or no requests left).</summary>
    internal bool Throttled { get; init; }
}
