using Aw.Kernel.Testing;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Infrastructure.Forge;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Forge;

/// <summary>The git reads of 'open_draft_pr' (issue 6266) in a temporary repository: a branch's commit, whether a commit contains another, and whether origin's branch already holds one.</summary>
[Lane(TestLane.Integration)]
public sealed class GitBranchTipsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_the_commit_of_a_branch_and_null_for_one_that_is_not_there()
    {
        using var repo = await TempGitRepo.Create();
        var head = await repo.Git("rev-parse", "HEAD");
        _ = await repo.Git("branch", "wf/fix/1-2-build/work");
        var tips = new GitBranchTips(new ProcessToolRunner());

        Assert.Equal(head, await tips.Tip(repo.Path, "wf/fix/1-2-build/work", Token));
        Assert.Null(await tips.Tip(repo.Path, "wf/fix/1-2-review/work", Token));
        Assert.Null(await tips.Tip(repo.Path, "--all", Token));
        Assert.Null(await tips.Tip(Path.Combine(repo.Path, "missing"), "main", Token));
    }

    [Fact]
    public async Task Reads_what_origin_had_of_a_branch_and_null_for_one_never_pushed()
    {
        using var repo = await TempGitRepo.Create(commits: 2);
        var older = await repo.Git("rev-parse", "HEAD~1");
        _ = await repo.Git("update-ref", "refs/remotes/origin/work", older);
        IBranchTips tips = new GitBranchTips(new ProcessToolRunner());

        Assert.Equal(older, await tips.Pushed(repo.Path, "work", Token));
        Assert.Null(await tips.Pushed(repo.Path, "other", Token));
        Assert.Null(await tips.Pushed(repo.Path, "--all", Token));
    }

    [Fact]
    public async Task Says_whether_a_commit_contains_another()
    {
        using var repo = await TempGitRepo.Create(commits: 2);
        var newer = await repo.Git("rev-parse", "HEAD");
        var older = await repo.Git("rev-parse", "HEAD~1");
        var tips = new GitBranchTips(new ProcessToolRunner());

        Assert.True(await tips.Contains(repo.Path, newer, older, Token));
        Assert.False(await tips.Contains(repo.Path, older, newer, Token));
        Assert.False(await tips.Contains(repo.Path, newer, new string('c', 40), Token));
        Assert.False(await tips.Contains(repo.Path, newer, "--all", Token));
    }

    [Fact]
    public async Task Says_whether_a_branch_of_origin_already_holds_a_commit()
    {
        using var repo = await TempGitRepo.Create(commits: 2);
        var newer = await repo.Git("rev-parse", "HEAD");
        var older = await repo.Git("rev-parse", "HEAD~1");
        _ = await repo.Git("update-ref", "refs/remotes/origin/main", older);
        var tips = new GitBranchTips(new ProcessToolRunner());

        Assert.True(await tips.OnRemoteBranch(repo.Path, older, "main", Token));
        Assert.False(await tips.OnRemoteBranch(repo.Path, newer, "main", Token));
        Assert.False(await tips.OnRemoteBranch(repo.Path, older, "trunk", Token));
        Assert.False(await tips.OnRemoteBranch(repo.Path, older, "--all", Token));
        Assert.False(await tips.OnRemoteBranch(repo.Path, "HEAD", "main", Token));
    }
}
