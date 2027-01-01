using Aw.Kernel.Testing;
using Aw.Sindri.Host.Workshop;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Tests.Workflow.Effects;
using Aw.Workshop.Core;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: which commits of a worktree are the repo's own.</summary>
[Lane(TestLane.Integration)]
public sealed class GitWorkshopOriginsTests
{
    private const string Url = "https://example.com/owner/demo.git";

    [Fact]
    public async Task A_commit_made_here_is_the_repos_own()
    {
        using var repo = await TempGitRepo.Create();
        _ = await repo.Git("remote", "add", "team", Url);
        _ = await repo.Git("commit", "-q", "--allow-empty", "-m", "made here");

        Assert.Null(await Doubt(repo));
    }

    [Fact]
    public async Task A_commit_on_a_branch_of_the_repos_own_remote_is_the_repos_own()
    {
        using var repo = await TempGitRepo.Create();
        _ = await repo.Git("remote", "add", "team", Url);
        var commit = await Fetched(repo);
        Assert.Contains("may come from a fork", await Doubt(repo), StringComparison.Ordinal);

        _ = await repo.Git("update-ref", "refs/remotes/team/feature", commit);

        Assert.Null(await Doubt(repo));
    }

    [Theory]
    [InlineData("remote.origin.fetch", "+refs/pull/*/head:refs/remotes/origin/pr/*")]
    [InlineData("remote.other.fetch", "+refs/heads/*:refs/remotes/origin/other/*")]
    [InlineData("remote.origin.fetch", "+refs/*:refs/remotes/*")]
    [InlineData("remote.other.fetch", "+refs/heads/*:refs/remotes/*")]
    [InlineData("remote.origin.fetch", "+refs/*:refs/*")]
    public async Task A_remote_that_also_fetches_other_peoples_branches_proves_nothing(string key, string fetch)
    {
        using var repo = await TempGitRepo.Create();
        _ = await repo.Git("remote", "add", "origin", Url);
        _ = await repo.Git("update-ref", "refs/remotes/origin/pr/1", await Fetched(repo));
        _ = await repo.Git("config", "--add", key, fetch);

        Assert.Contains("also fetches", await Doubt(repo), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_remotes_without_an_origin_leave_a_doubt()
    {
        using var repo = await TempGitRepo.Create();
        _ = await repo.Git("remote", "add", "team", Url);
        _ = await repo.Git("remote", "add", "friend", "https://example.com/friend/demo.git");

        Assert.Contains("which remote", await Doubt(repo), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_leading_hyphen_remote_name_is_refused()
    {
        using var repo = await TempGitRepo.Create();
        _ = await repo.Git("config", "remote.-bad.url", Url);
        _ = await repo.Git("config", "remote.-bad.fetch", "+refs/heads/*:refs/remotes/-bad/*");

        Assert.Contains("which remote", await Doubt(repo), StringComparison.Ordinal);
    }

    [Fact]
    public void A_git_config_error_fails_closed()
    {
        var (lines, failed) = ProofGit.ParseConfig(128, string.Empty);
        var (emptyLines, emptyFailed) = ProofGit.ParseConfig(1, string.Empty);

        Assert.Null(lines);
        Assert.Equal("git can't read the repo's remotes", failed);
        Assert.NotNull(emptyLines);
        Assert.Empty(emptyLines);
        Assert.Null(emptyFailed);
    }

    [Fact]
    public async Task A_folder_without_git_has_no_commit()
    {
        using var home = new Ledger.TempHome();

        Assert.Equal((null, "git can't read this worktree's commit"), await Of(home.Path));
    }

    // a commit with the owner's own author name that git's log here never saw being made
    private static async Task<string> Fetched(TempGitRepo repo)
    {
        var commit = (await repo.Git("commit-tree", "HEAD^{tree}", "-p", "HEAD", "-m", "fetched")).Trim();
        _ = await repo.Git("reset", "-q", "--hard", commit);
        return commit;
    }

    private static async Task<string?> Doubt(TempGitRepo repo) => (await Of(repo.Path)).Doubt;

    private static async Task<(string? Commit, string? Doubt)> Of(string path)
    {
        var (commit, doubt) = await new GitWorkshopOrigins(new ProofGit()).Of(new WorkshopTarget("demo", path, path), TestContext.Current.CancellationToken);
        return (commit, doubt);
    }
}
