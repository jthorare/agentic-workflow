using System.Net;
using System.Text.Json;
using Aw.Forge.Core;
using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>What a 403 or a 429 means: a rate limit, an organization's SSO rule, or a refusal the caller reads.</summary>
internal sealed partial class GitHubApi
{
    private const string SsoHeader = "X-GitHub-SSO";
    private const string SecondaryRateLimitWords = "secondary rate";

    // A JSON answer: the parsed body and the next link, unless the body says it is a rate limit.
    private static Result<GitHubReply> Answer(HttpResponseMessage response, string text, bool strict)
    {
        var (next, badNext) = NextPage(response);
        var parsed = ParseBody(text);
        if (NamesSecondaryRateLimit(response, parsed))
        {
            return RateLimit(response, strict);
        }

        return new GitHubReply((int)response.StatusCode, parsed, next, BadNext: badNext, Malformed: text.Length > 0 && parsed.ValueKind == JsonValueKind.Undefined);
    }

    // A strict read gets the rate limit as a reply that says how long to wait; every other caller gets the port error.
    private static Result<GitHubReply> RateLimit(HttpResponseMessage response, bool strict) =>
        strict
            ? new GitHubReply((int)response.StatusCode, default, Next: null, RetryAfter: RetryDelay(response)) { Throttled = true }
            : ForgeErrors.RateLimited.With("the forge is rate limiting this credential");

    private static bool IsJson(HttpResponseMessage response) =>
        response.Content.Headers.ContentType?.MediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true;

    // why: Retry-After is seconds or an HTTP date; X-RateLimit-Reset is epoch seconds. Both are read against the reply's own Date, never this machine's clock.
    private static TimeSpan? RetryDelay(HttpResponseMessage response)
    {
        if (response.Headers.RetryAfter is { } after)
        {
            if (after.Delta is { } delta)
            {
                return delta;
            }

            if (after.Date is { } when && response.Headers.Date is { } now)
            {
                return when > now ? when - now : TimeSpan.Zero;
            }
        }

        if (response.Headers.TryGetValues("X-RateLimit-Reset", out var reset)
            && long.TryParse(reset.FirstOrDefault(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var epoch)
            && response.Headers.Date is { } date)
        {
            var at = DateTimeOffset.FromUnixTimeSeconds(epoch);
            return at > date ? at - date : TimeSpan.Zero;
        }

        return null;
    }

    // why: GitHub's secondary rate limit is a 403 with Retry-After and no X-RateLimit-Remaining: 0; read as a refusal it would skip the repo instead of stopping the pass
    private static bool IsRateLimited(HttpResponseMessage response, int status) =>
        status == 429 || (status == 403 && (response.Headers.RetryAfter is not null
            || (response.Headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.FirstOrDefault() == "0")));

    // why (#5289): GitHub's SSO refusal is a 403 the repo did not decide; the header's link, the body and the token stay out of the error.
    // A strict read keeps it as a 403 reply, so the observation records a refused read.
    private static bool IsSsoRefusal(HttpResponseMessage response, bool strict) =>
        !strict && response.StatusCode == HttpStatusCode.Forbidden && response.Headers.Contains(SsoHeader);

    // why (#5289): GitHub may name a secondary rate limit only in the error message, with no rate-limit header; read as a refusal it would skip the repo instead of stopping the pass
    private static bool NamesSecondaryRateLimit(HttpResponseMessage response, JsonElement body) =>
        response.StatusCode == HttpStatusCode.Forbidden && body.Str("message").Contains(SecondaryRateLimitWords, StringComparison.OrdinalIgnoreCase);
}
