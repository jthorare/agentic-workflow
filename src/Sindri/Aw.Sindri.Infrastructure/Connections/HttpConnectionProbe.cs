using System.Globalization;
using System.Net.Http.Headers;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Infrastructure.Connections.GitHub;

namespace Aw.Sindri.Infrastructure.Connections;

/// <summary>IConnectionProbe over an authenticated HTTPS GET. The error names the status, never the token or the body.</summary>
/// <param name="http">The HTTP client.</param>
internal sealed class HttpConnectionProbe(HttpClient http) : IConnectionProbe
{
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
                return Unit.Value;
            }

            // why (#5150): GitHub's SSO refusal and its body-only secondary rate limit are 403s a new sign-in can't fix
            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden && GitHubForbidden.IsGitHub(request.RequestUri))
            {
                if (GitHubForbidden.IsSso(response))
                {
                    return GitHubForbidden.SsoRequired();
                }

                if (await GitHubForbidden.NamesSecondaryRateLimit(response, cancellationToken).ConfigureAwait(false))
                {
                    return SindriErrors.ConnectionRateLimited.With("GitHub is rate limiting this connection; wait a minute and test again");
                }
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
}
