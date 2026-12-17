using System.Net;
using Aw.Forge.Core;
using Aw.Forge.Core.Refs;

namespace Aw.Forge.Tests.GitHub;

/// <summary>#5289's guard: a 403 that GitHub marks neither as SSO nor as a rate limit is still AW-FORGE-009 with GitHub's message, whatever its body holds.</summary>
[Trait("Lane", "unit")]
public sealed class GitHubApiPlainForbiddenTests
{
    private static readonly ForgeRepo _repo = new("github.com", "acme", "widgets");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("""{"message":"Resource not accessible by personal access token"}""")]
    [InlineData("""{"message":"Must have admin rights to Repository."}""")]
    [InlineData("<html><body>Forbidden</body></html>")]
    [InlineData("")]
    [InlineData("""{"message":42}""")]
    [InlineData("""["You have exceeded a secondary rate limit"]""")]
    public async Task A_403_without_the_sso_header_or_a_rate_limit_is_AW_FORGE_009(string body)
    {
        var http = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden, body);

        var result = await ForbiddenForge.Build(http).DefaultBranch(_repo, Ct);

        Assert.True(result.IsError);
        Assert.Equal(ForgeErrors.Refused.Code, result.Error.Code);
    }

    [Fact]
    public async Task A_plain_403_keeps_githubs_message()
    {
        var http = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden, """{"message":"Resource not accessible by personal access token"}""");

        var result = await ForbiddenForge.Build(http).DefaultBranch(_repo, Ct);

        Assert.Equal("Resource not accessible by personal access token", result.Error.Message);
    }

    [Fact]
    public async Task A_200_with_the_sso_partial_results_header_is_still_read()
    {
        var http = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.OK, """{"default_branch":"main"}""", ("X-GitHub-SSO", "partial-results; organizations=21955855,20582480"));

        var result = await ForbiddenForge.Build(http).DefaultBranch(_repo, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal("main", result.Value);
    }
}
