using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Control;

/// <summary>Matching a checkout to a profiled repo by origin remote (Executor MCP layer, PR 2).</summary>
[Lane(TestLane.Unit)]
public sealed class RepoScopeRemoteTests
{
    [Theory]
    [InlineData("https://github.com/Acme/Api.git", "github.com/acme/api")]
    [InlineData("git@github.com:acme/api.git", "github.com/acme/api")]
    [InlineData("ssh://git@github.com:22/acme/api", "github.com/acme/api")]
    [InlineData("https://user@github.com/acme/api/", "github.com/acme/api")]
    [InlineData("github.com/acme/api", "github.com/acme/api")]
    [InlineData("/local/path/repo", null)]
    [InlineData("https://github.com/acme", null)]
    [InlineData("", null)]
    [InlineData("file:///home/me/repo", null)]
    [InlineData("../upstream/repo", null)]
    [InlineData("https://github.com/acme/.git", null)]
    [InlineData("https://github.com/acme/api/tree", null)]
    public void A_remote_is_reduced_to_host_owner_and_repo(string url, string? expected) => Assert.Equal(expected, RepoScope.NormalizeRemote(url));

    [Fact]
    public void One_repo_with_the_same_remote_in_another_spelling_matches()
    {
        var found = RepoScope.ByNormalizedRemote("git@github.com:acme/api.git", [(RepoName.From("api"), "https://github.com/acme/api"), (RepoName.From("web"), "https://github.com/acme/web")]);

        Assert.Equal(RepoName.From("api"), found);
    }

    [Fact]
    public void Two_repos_with_the_same_remote_match_nothing()
    {
        var found = RepoScope.ByNormalizedRemote("https://github.com/acme/api", [(RepoName.From("a"), "https://github.com/acme/api"), (RepoName.From("b"), "git@github.com:acme/api.git")]);

        Assert.Null(found);
    }

    [Fact]
    public void An_unparseable_remote_matches_nothing() =>
        Assert.Null(RepoScope.ByNormalizedRemote("not a remote", [(RepoName.From("a"), "not a remote")]));
}
