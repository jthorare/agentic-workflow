using System.Net;

namespace Aw.Sindri.Tests.Connections;

/// <summary>Answers every request with a 403 carrying the given body and headers (#5150): GitHub's SSO and secondary rate limit shapes, and plain refusals.</summary>
/// <param name="body">The response body.</param>
/// <param name="headers">Response headers to add.</param>
internal sealed class GitHubForbiddenHandler(string body, params (string Name, string Value)[] headers) : HttpMessageHandler
{
    /// <summary>GitHub's body for a secondary rate limit: the error message names it.</summary>
    internal const string SecondaryLimitBody = """{"message":"You have exceeded a secondary rate limit. Please wait a few minutes before you try again."}""";

    /// <summary>The value of the authorization request in <see cref="SsoHeader"/>; no error may hold it.</summary>
    internal const string SsoRequest = "AAAAsso-request-value-7781";

    /// <summary>GitHub's header on a 403 for an organization that wants the token authorized for SAML SSO.</summary>
    internal static (string Name, string Value) SsoHeader => ("X-GitHub-SSO", "required; url=https://github.com/orgs/acme/sso?authorization_request=" + SsoRequest);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent(body) };
        foreach (var (name, value) in headers)
        {
            _ = response.Headers.TryAddWithoutValidation(name, value);
        }

        return Task.FromResult(response);
    }
}
