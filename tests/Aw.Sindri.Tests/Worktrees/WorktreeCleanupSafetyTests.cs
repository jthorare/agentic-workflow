using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>Worktree clean-up safety (#5027): merge checks read the tree's checked-out HEAD (not only the recorded branch), and a tip on any main ref's first-parent chain is never merged.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeCleanupSafetyTests
{
    [Fact]
    public async Task Sweep_and_list_keep_a_tree_with_commits_on_a_detached_head_even_when_its_recorded_branch_merged()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var made = (await rig.Create(human, "feat/merged")).Value;
        await WorktreeRig.Commit(made.Path);
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "merge feat/merged", "feat/merged");
        await TempGitRepo.GitIn(made.Path, "checkout", "-q", "--detach");
        await WorktreeRig.Commit(made.Path);
        var detachedHead = await TempGitRepo.GitOut(made.Path, "rev-parse", "HEAD");

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked);
        var dryRun = await rig.Sweep(human, apply: false);
        var applied = await rig.Sweep(human, apply: true);

        Assert.False(view.Merged || view.Reclaimable);
        Assert.Empty(dryRun.Value.Reclaimed);
        Assert.Empty(applied.Value.Reclaimed);
        Assert.True(Directory.Exists(made.Path));
        Assert.Equal(detachedHead, await TempGitRepo.GitOut(made.Path, "rev-parse", "HEAD"));
    }

    [Fact]
    public async Task Sweep_and_list_keep_a_tree_switched_to_another_branch_even_when_its_recorded_branch_merged()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var made = (await rig.Create(human, "feat/merged")).Value;
        await WorktreeRig.Commit(made.Path);
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "merge feat/merged", "feat/merged");
        await TempGitRepo.GitIn(made.Path, "switch", "-q", "-c", "feat/other");
        await WorktreeRig.Commit(made.Path);
        _ = await rig.Repo.Git("update-ref", "refs/remotes/origin/feat/other", "refs/heads/feat/other");

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked);
        var applied = await rig.Sweep(human, apply: true);

        Assert.False(view.Merged || view.Reclaimable);
        Assert.Empty(applied.Value.Reclaimed);
        Assert.True(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task Sweep_keeps_a_fresh_tree_on_origin_main_when_local_main_merged_origin_main_as_second_parent()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var baseline = await rig.Repo.Git("rev-parse", "HEAD");
        var made = (await rig.Create(human, "feat/fresh")).Value;
        var originMain = await rig.CommitOnMain("origin moves on");
        _ = await rig.Repo.Git("update-ref", "refs/remotes/origin/main", originMain);
        _ = await rig.Repo.Git("reset", "-q", "--hard", baseline);
        _ = await rig.CommitOnMain("local main commit");
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "pull origin/main", "origin/main");
        await TempGitRepo.GitIn(made.Path, "merge", "-q", "--ff-only", originMain);

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked);
        var swept = await rig.Sweep(human, apply: true);

        Assert.False(view.Merged || view.Reclaimable);
        Assert.Empty(swept.Value.Reclaimed);
        Assert.True(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task Sweep_keeps_a_tree_whose_branch_is_unmerged_when_its_head_is_detached_at_merged_work()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var made = await UnmergedTreeOnMergedWork(rig);

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked && string.Equals(w.Path, made.Path, StringComparison.Ordinal));
        var swept = await rig.Sweep(human, apply: true);

        Assert.False(view.Merged || view.Reclaimable);
        Assert.DoesNotContain(swept.Value.Reclaimed, w => string.Equals(w.Path, made.Path, StringComparison.Ordinal));
        Assert.True(Directory.Exists(made.Path));
    }

    [Fact]
    public async Task Reuse_clean_never_takes_a_tree_whose_branch_is_unmerged_when_its_head_is_detached_at_merged_work()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var made = await UnmergedTreeOnMergedWork(rig);
        _ = await rig.Sweep(human, apply: true);   // takes the merged tree, so only the unmerged one could be reused

        var view = (await rig.Create(human, "feat/new", reuseClean: true)).Value;

        Assert.False(string.Equals(made.Path, view.Path, StringComparison.Ordinal));
        Assert.Contains(await rig.Tracked(), w => string.Equals(w.Path, made.Path, StringComparison.Ordinal) && string.Equals(w.Branch, "feat/pay", StringComparison.Ordinal));
    }

    // 'feat/pay' has a commit of its own that main lacks; its HEAD is detached at the tip of 'feat/login', which came into main through a merge commit
    private static async Task<WorktreeView> UnmergedTreeOnMergedWork(WorktreeRig rig)
    {
        var human = WorktreeRig.Human();
        var pay = (await rig.Create(human, "feat/pay")).Value;
        await WorktreeRig.Commit(pay.Path);
        var login = (await rig.Create(human, "feat/login")).Value;
        await WorktreeRig.Commit(login.Path);
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "merge feat/login", "feat/login");
        await TempGitRepo.GitIn(pay.Path, "checkout", "-q", "--detach", "feat/login");
        return pay;
    }
}
