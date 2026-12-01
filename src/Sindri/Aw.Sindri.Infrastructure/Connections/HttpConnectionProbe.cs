using System.Collections.Frozen;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Infrastructure.Connections;

/// <summary>
/// IConnectionProbe over an authenticated HTTPS GET. The error names the status, never the token or the body. Slack answers every Web API call 200, with
/// 'ok:false' for a revoked or invalid token (messages spec §5.1), so on a slack.com host the probe also reads 'ok' and only Slack's short error slug.
/// </summary>
/// <param name="http">The HTTP client.</param>
internal sealed class HttpConnectionProbe(HttpClient http) : IConnectionProbe
{
    // Slack's slugs for a token it no longer takes: the test says to sign in again (Reconnect).
    private static readonly FrozenSet<string> _tokenSlugs = new[] { "invalid_auth", "not_authed", "token_revoked", "token_expired", "account_inactive" }.ToFrozenSet(StringComparer.Ordinal);

    private readonly HttpClient _http = http;

    public async ValueTask<Result<Unit>> Probe(string url, TokenSet tokens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return IsSlack(request.RequestUri) ? await SlackOk(response, cancellationToken).ConfigureAwait(false) : Unit.Value;
            }

            var status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
            return response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                ? SindriErrors.ConnectionNeedsSignIn.With($"the provider answered {status} to the probe")
                : SindriErrors.ConnectionRefreshFailed.With($"the provider answered {status} to the probe");
        }
        catch (HttpRequestException)
        {
            return SindriErrors.ConnectionRefreshFailed.With("the provider could not be reached");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SindriErrors.ConnectionRefreshFailed.With("the provider did not answer in time");
        }
    }

    private static bool IsSlack(Uri? url) => url is not null && SlackHostRule.IsSlack(url);

    // Slack's 200: ok:true passes; ok:false with a token slug needs a new token (Reconnect), any other ok:false or a body that is not Slack's JSON fails the test.
    private static async ValueTask<Result<Unit>> SlackOk(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
            {
                return Unit.Value;
            }

            var slug = Slug(root);
            return _tokenSlugs.Contains(slug)
                ? SindriErrors.ConnectionNeedsSignIn.With($"Slack answered ok:false ({slug}) to the probe")
                : SindriErrors.ConnectionRefreshFailed.With($"Slack answered ok:false ({slug}) to the probe");
        }
        catch (JsonException)
        {
            return SindriErrors.ConnectionProviderChanged.With("Slack's answer to the probe is not JSON");
        }
    }

    // Slack's error slug when it is plain lowercase (so nothing a reply makes up reaches the reason), else 'unknown'.
    private static string Slug(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String
            && error.GetString() is { Length: > 0 and <= 64 } text && text.All(static c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')
                ? text
                : "unknown";
}
