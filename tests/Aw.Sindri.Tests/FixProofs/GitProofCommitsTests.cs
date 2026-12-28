using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The commits a proof compares, read from a real repository (issue 7049).</summary>
[Lane(TestLane.Integration)]
public sealed class GitProofCommitsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Finds_the_head_the_start_of_the_branch_and_what_builds_on_what()
    {
        using var repo = await TempGitRepo.Create(commits: 2);
        var newer = await repo.Git("rev-parse", "HEAD");
        var older = await repo.Git("rev-parse", "HEAD~1");
        _ = await repo.Git("update-ref", "refs/remotes/origin/main", older);
        _ = await repo.Git("symbolic-ref", "refs/remotes/origin/HEAD", "refs/remotes/origin/main");
        var commits = new GitProofCommits(new ProcessToolRunner());

        Assert.Equal(newer, await commits.Find(repo.Path, "HEAD", Token));
        Assert.Equal(older, await commits.Find(repo.Path, older[..10], Token));
        Assert.Equal(older, await commits.Start(repo.Path, newer, Token));
        Assert.True(await commits.Follows(repo.Path, newer, older, Token));
        Assert.False(await commits.Follows(repo.Path, older, newer, Token));
    }

    [Theory]
    [InlineData("HEAD~1")]
    [InlineData("--all")]
    [InlineData("main")]
    [InlineData("cccccccccccccccccccccccccccccccccccccccc")]
    public async Task Anything_but_a_commit_it_has_is_not_found(string commit)
    {
        using var repo = await TempGitRepo.Create(commits: 2);
        var commits = new GitProofCommits(new ProcessToolRunner());

        Assert.Null(await commits.Find(repo.Path, commit, Token));
        Assert.Null(await commits.Start(repo.Path, commit, Token));
    }
}
