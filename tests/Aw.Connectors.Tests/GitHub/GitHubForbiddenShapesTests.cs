using System.Globalization;
using System.Net;
using Aw.Connectors.Core.GitHub;
using Aw.Connectors.Infrastructure.GitHub;
using Aw.Connectors.Testing.GitHub;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Connectors.Tests.GitHub;

/// <summary>
/// #5150: two GitHub 403s that a new sign-in can't fix must not be AW-CONNECTORS-007 (the Reviews list reads 007 as "Reconnect GitHub").
/// The shapes are GitHub's: a 403 with an X-GitHub-SSO header when the organization wants the token authorized for SAML SSO, and a 403
/// whose error message names a secondary rate limit, with no rate-limit header ("Otherwise, wait for at least one minute before retrying").
/// </summary>
public sealed class GitHubForbiddenShapesTests : IDisposable
{
    private const string Repo = "acme/widgets";
    private const string Bearer = "tok_unit_test_value_42";
    private const string SsoRequest = "AAAAsso-request-value-7781";
    private const string SsoRequiredCode = "AW-CONNECTORS-010";

    private readonly FakeGitHubServer _server = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero));

    public void Dispose() => _server.Dispose();

    private static GitHubCursor Start => GitHubCursor.From(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GitHubClient Client()
        => new(new HttpClient(_server), new GitHubClientSettings { Token = Bearer }, new PublicResolver(), _clock);

    private void ScriptForbidden(string body, string? sso = null)
        => _ = _server.Script(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent(body) };
            if (sso is not null)
            {
                response.Headers.Add("X-GitHub-SSO", sso);
            }

            return response;
        });

    [Fact, Trait("Lane", "unit")]
    public async Task A_403_with_the_sso_header_is_its_own_error_and_not_access_denied()
    {
        ScriptForbidden(
            """{"message":"Resource protected by organization SAML enforcement. You must grant your Personal Access token access to this organization.","documentation_url":"https://docs.github.com/articles/authenticating-to-a-github-organization-with-saml-single-sign-on/"}""",
            sso: $"required; url=https://github.com/orgs/acme/sso?authorization_request={SsoRequest}");

        var result = await Client().Issues(Repo, Start, 100, before: null, Ct);

        Assert.True(result.IsError);
        Assert.Equal(SsoRequiredCode, result.Error.Code);
        Assert.Contains("SSO", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_sso_error_carries_no_sso_link_no_body_text_and_no_token()
    {
        ScriptForbidden(
            """{"message":"Resource protected by organization SAML enforcement. body-marker-5150"}""",
            sso: $"required; url=https://github.com/orgs/acme/sso?authorization_request={SsoRequest}");

        var result = await Client().PullReviews(Repo, 12, "ccc", Ct);

        Assert.True(result.IsError);
        Assert.Equal(SsoRequiredCode, result.Error.Code);
        Assert.DoesNotContain(SsoRequest, result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("authorization_request", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("body-marker-5150", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Bearer, result.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"message":"You have exceeded a secondary rate limit. Please wait a few minutes before you try again.","documentation_url":"https://docs.github.com/rest/overview/rate-limits-for-the-rest-api#about-secondary-rate-limits"}""")]
    [InlineData("""{"message":"You have exceeded a SECONDARY RATE limit and have been temporarily blocked from content creation."}""")]
    public async Task A_403_whose_body_alone_names_a_secondary_rate_limit_stops_the_run_as_rate_limited_for_a_minute(string body)
    {
        ScriptForbidden(body);

        var result = await Client().Issues(Repo, Start, 100, before: null, Ct);

        Assert.Null(result.IsError ? result.Error.Code : null);
        Assert.Empty(result.Value.Items);
        Assert.Equal(_clock.GetUtcNow().AddSeconds(60), result.Value.RateLimitedUntil);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_body_only_secondary_rate_limit_stops_the_review_read_as_rate_limited_too()
    {
        ScriptForbidden("""{"message":"You have exceeded a secondary rate limit. Please wait a few minutes before you try again."}""");

        var result = await Client().PullReviews(Repo, 12, "ccc", Ct);

        Assert.Null(result.IsError ? result.Error.Code : null);
        Assert.Equal(_clock.GetUtcNow().AddSeconds(60), result.Value.RateLimitedUntil);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_body_only_secondary_rate_limit_waits_a_minute_and_not_until_the_hourly_reset()
    {
        // GitHub sends x-ratelimit-reset on ordinary replies too: with requests left it is the hourly limit's reset, not this wait
        _ = _server.Script(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent("""{"message":"You have exceeded a secondary rate limit. Please wait a few minutes before you try again."}"""),
            };
            response.Headers.Add("x-ratelimit-remaining", "4000");
            response.Headers.Add("x-ratelimit-reset", _clock.GetUtcNow().AddMinutes(50).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            return response;
        });

        var result = await Client().Issues(Repo, Start, 100, before: null, Ct);

        Assert.Null(result.IsError ? result.Error.Code : null);
        Assert.Equal(_clock.GetUtcNow().AddSeconds(60), result.Value.RateLimitedUntil);
    }

    private sealed class PublicResolver : IHostResolver
    {
        public ValueTask<IReadOnlyList<IPAddress>> Resolve(string host, CancellationToken cancellationToken)
            => ValueTask.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Parse("140.82.112.5")]);
    }
}
