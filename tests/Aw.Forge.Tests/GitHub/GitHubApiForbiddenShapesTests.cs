using System.Net;
using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.GitHub;

namespace Aw.Forge.Tests.GitHub;

/// <summary>
/// #5289: two GitHub 403s that are not a plain refusal of the repo (AW-FORGE-009). A 403 with an X-GitHub-SSO header means the organization wants the
/// token authorized for SAML SSO (AW-FORGE-010), and a 403 whose error message names a secondary rate limit, with no rate-limit header, is a rate limit (AW-FORGE-006).
/// </summary>
[Trait("Lane", "unit")]
public sealed class GitHubApiForbiddenShapesTests
{
    private const string SsoRequest = "AAAAsso-request-value-7781";
    private static readonly ForgeRepo _repo = new("github.com", "acme", "widgets");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_403_with_the_sso_header_is_AW_FORGE_010_in_plain_words()
    {
        var http = new StubHandler().On(
            HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden,
            """{"message":"Resource protected by organization SAML enforcement. body-marker-5289"}""",
            ("X-GitHub-SSO", "required; url=https://github.com/orgs/acme/sso?authorization_request=" + SsoRequest));

        var result = await ForbiddenForge.Build(http).DefaultBranch(_repo, Ct);

        Assert.True(result.IsError);
        Assert.Equal("AW-FORGE-010", result.Error.Code);
        Assert.Contains("SSO", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SsoRequest, result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("authorization_request", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("body-marker-5289", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ForbiddenForge.Secret, result.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"message":"You have exceeded a secondary rate limit. Please wait a few minutes before you try again.","documentation_url":"https://docs.github.com/rest/overview/rate-limits-for-the-rest-api#about-secondary-rate-limits"}""")]
    [InlineData("""{"message":"You have exceeded a SECONDARY RATE limit and have been temporarily blocked from content creation."}""")]
    public async Task A_403_whose_body_alone_names_a_secondary_rate_limit_is_AW_FORGE_006(string body)
    {
        var http = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden, body);

        var result = await ForbiddenForge.Build(http).DefaultBranch(_repo, Ct);

        Assert.True(result.IsError);
        Assert.Equal("AW-FORGE-006", result.Error.Code);
    }

    [Fact]
    public async Task A_body_only_secondary_rate_limit_with_requests_left_is_still_AW_FORGE_006()
    {
        var http = new StubHandler().On(
            HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden,
            """{"message":"You have exceeded a secondary rate limit. Please wait a few minutes before you try again."}""",
            ("X-RateLimit-Remaining", "4000"), ("X-RateLimit-Reset", "1797400000"));

        var result = await ForbiddenForge.Build(http).DefaultBranch(_repo, Ct);

        Assert.True(result.IsError);
        Assert.Equal("AW-FORGE-006", result.Error.Code);
    }

    [Fact]
    public async Task A_strict_read_marks_a_body_only_secondary_rate_limit_as_throttled()
    {
        var http = new StubHandler().On(
            HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden,
            """{"message":"You have exceeded a secondary rate limit. Please wait a few minutes before you try again."}""");

        var reply = await ForbiddenForge.Api(http).StrictGet("github.com", GitHubApi.Rest("github.com", "/repos/acme/widgets"), Ct);

        Assert.True(reply.IsSuccess);
        Assert.True(reply.Value.Throttled);
    }

    [Fact]
    public async Task A_strict_read_keeps_the_sso_refusal_as_a_403_reply()
    {
        var http = new StubHandler().On(
            HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden, """{"message":"SAML enforcement"}""",
            ("X-GitHub-SSO", "required"));

        var reply = await ForbiddenForge.Api(http).StrictGet("github.com", GitHubApi.Rest("github.com", "/repos/acme/widgets"), Ct);

        Assert.True(reply.IsSuccess);
        Assert.Equal(403, reply.Value.Status);
        Assert.False(reply.Value.Throttled);
    }
}
