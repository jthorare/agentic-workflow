using Aw.Context.Core.Engine;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Features.ContextCalls;
using Aw.Sindri.Host.IndexSources;

namespace Aw.Sindri.Tests.IndexSources;

/// <summary>A listed GitHub repo is placed by the clone's origin remote, whatever its folder is called, and one that can't be placed is named (issue 6441).</summary>
public sealed class GitHubPlacesTests
{
    private static readonly Dictionary<string, PullRepo?> _clones = new(StringComparer.Ordinal)
    {
        ["widgets-second"] = new PullRepo("github.com", "Acme", "Widgets"),
        ["gadgets"] = null,
    };

    [Theory, Trait("Lane", "unit")]
    [InlineData("acme/widgets", "widgets-second")]
    [InlineData("acme/gadgets", "gadgets")]
    public void A_listed_repo_is_the_clone_of_that_origin_else_the_one_of_that_name(string listed, string repo)
    {
        var map = new ProfileRepoMap([listed], [.. _clones.Keys.Select(ContextRepoName.From)], _clones);

        Assert.Equal(repo, map.Find(listed)?.Repo.Value);
        Assert.Empty(map.Unplaced);
    }

    [Fact, Trait("Lane", "unit")]
    public void Doctor_names_each_listed_repo_that_no_profile_repo_matches()
    {
        var row = Assert.Single(GitHubPlacesDoctorChecks.Rows(["acme/widgets", "acme/lost"], _clones));

        Assert.Equal(("context:index-github-repos", CheckState.Warn), (row.Name, row.State));
        Assert.Contains("acme/lost", row.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("acme/widgets", row.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Doctor_says_nothing_when_every_listed_repo_has_a_place() =>
        Assert.Empty(GitHubPlacesDoctorChecks.Rows(["acme/widgets"], _clones));
}
