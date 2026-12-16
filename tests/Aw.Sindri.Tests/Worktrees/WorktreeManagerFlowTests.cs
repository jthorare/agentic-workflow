using Aw.Kernel.Testing;
using Aw.Sindri.Core;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The Ph3 signal of the worktree manager (D13), over a real git repo: create, list, a dirty remove (SND-WT-004), and a sweep that lists only the clean, merged trees and never forces.</summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeManagerFlowTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_puts_the_tree_in_the_one_worktree_root_and_list_shows_it()
    {
        using var rig = await WorktreeRig.Create();

        var made = await rig.Create(WorktreeRig.Human(), "feat/login");
        var listed = await rig.List(WorktreeRig.Human());

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(Path.Combine(rig.Root, "feat-login"), made.Value.Path);
        Assert.True(Directory.Exists(made.Value.Path));
        Assert.Matches("^wt_[0-9a-f]{12}$", made.Value.WorktreeId!.Value.Value);
        var view = Assert.Single(listed.Value.Worktrees, w => w.Tracked);
        Assert.Equal(made.Value.WorktreeId, view.WorktreeId);
        Assert.Equal(("demo", "feat/login", WorktreeSettings()), (view.Repo, view.Branch, view.Strategy));
        Assert.False(view.Reclaimable);
        Assert.Contains(Path.GetFileName(made.Value.Path), await rig.Repo.Git("worktree", "list", "--porcelain"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_twice_answers_the_same_worktree()
    {
        using var rig = await WorktreeRig.Create();

        var first = await rig.Create(WorktreeRig.Human(), "feat/x");
        var again = await rig.Create(WorktreeRig.Human(), "feat/x");

        Assert.Equal(first.Value.WorktreeId, again.Value.WorktreeId);
        _ = Assert.Single((await rig.List(WorktreeRig.Human())).Value.Worktrees, w => w.Tracked);
    }

    [Fact]
    public async Task Remove_of_a_tree_with_changes_is_SND_WT_004_and_leaves_it_as_it_is()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/dirty")).Value;
        await File.WriteAllTextAsync(Path.Combine(made.Path, "scratch.txt"), "work", Token);

        var removed = await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value);

        Assert.Equal(SindriErrors.WorktreeDirty.Code, removed.Error.Code);
        Assert.Contains("scratch.txt", removed.Error.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(made.Path, "scratch.txt")));
        _ = Assert.Single((await rig.List(WorktreeRig.Human())).Value.Worktrees, w => w.Tracked);
    }

    [Fact]
    public async Task Remove_of_a_clean_tree_removes_it_and_stops_tracking_it()
    {
        using var rig = await WorktreeRig.Create();
        var made = (await rig.Create(WorktreeRig.Human(), "feat/clean")).Value;

        var removed = await rig.Remove(WorktreeRig.Human(), made.WorktreeId!.Value.Value);

        Assert.True(removed.IsSuccess);
        Assert.False(Directory.Exists(made.Path));
        Assert.Empty((await rig.List(WorktreeRig.Human())).Value.Worktrees);
    }

    [Fact]
    public async Task Sweep_dry_run_lists_only_clean_merged_trees_and_removes_nothing()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var merged = (await rig.Create(human, "feat/merged")).Value;
        var fresh = (await rig.Create(human, "feat/fresh")).Value;
        var unmerged = (await rig.Create(human, "feat/unmerged")).Value;
        var dirty = (await rig.Create(human, "feat/dirty-merged")).Value;
        await WorktreeRig.Commit(merged.Path);
        await WorktreeRig.Commit(unmerged.Path);
        await WorktreeRig.Commit(dirty.Path);
        await File.WriteAllTextAsync(Path.Combine(dirty.Path, "wip.txt"), "wip", Token);
        await MergeIntoMain(rig, "feat/merged", "feat/dirty-merged");

        var sweep = await rig.Sweep(human);

        Assert.False(sweep.Value.Applied);
        Assert.Equal([merged.WorktreeId], sweep.Value.Reclaimed.Select(w => w.WorktreeId));
        Assert.All([merged, fresh, unmerged, dirty], w => Assert.True(Directory.Exists(w.Path)));
        Assert.Empty(sweep.Value.Skipped);
    }

    [Fact]
    public async Task Sweep_apply_removes_the_clean_merged_tree_and_keeps_every_other()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var merged = (await rig.Create(human, "feat/merged")).Value;
        var dirty = (await rig.Create(human, "feat/dirty-merged")).Value;
        await WorktreeRig.Commit(merged.Path);
        await WorktreeRig.Commit(dirty.Path);
        await File.WriteAllTextAsync(Path.Combine(dirty.Path, "wip.txt"), "wip", Token);
        await MergeIntoMain(rig, "feat/merged", "feat/dirty-merged");

        var sweep = await rig.Sweep(human, apply: true);

        Assert.True(sweep.Value.Applied);
        Assert.Equal([merged.WorktreeId], sweep.Value.Reclaimed.Select(w => w.WorktreeId));
        Assert.False(Directory.Exists(merged.Path));
        Assert.True(File.Exists(Path.Combine(dirty.Path, "wip.txt")));
        Assert.Equal([dirty.WorktreeId], (await rig.List(human)).Value.Worktrees.Select(w => w.WorktreeId));
    }

    [Fact]
    public async Task A_session_may_not_sweep()
    {
        using var rig = await WorktreeRig.Create();

        var sweep = await rig.Sweep(WorktreeRig.Session(), apply: true);

        Assert.Equal(SindriErrors.AuthRefused.Code, sweep.Error.Code);
    }

    [Fact]
    public async Task List_shows_worktrees_nobody_tracks_and_stale_keeps_only_those_and_the_reclaimable()
    {
        using var rig = await WorktreeRig.Create();
        var tracked = (await rig.Create(WorktreeRig.Human(), "feat/tracked")).Value;
        var orphan = Path.Combine(rig.Repo.Path, ".claude", "worktrees", "left-behind");
        _ = Directory.CreateDirectory(orphan);
        var byHand = Path.Combine(Path.GetDirectoryName(rig.Root)!, "by-hand");
        _ = await rig.Repo.Git("worktree", "add", "-b", "by-hand", byHand);

        var all = (await rig.List(WorktreeRig.Human())).Value.Worktrees;
        var stale = (await rig.List(WorktreeRig.Human(), stale: true)).Value.Worktrees;

        var untracked = all.Where(w => !w.Tracked).Select(w => w.Path).ToList();
        Assert.Equal(2, untracked.Count);
        Assert.True(untracked.Contains(orphan, StringComparer.Ordinal) && untracked.Contains(byHand, StringComparer.Ordinal));
        Assert.Equal(all.Count(w => !w.Tracked), stale.Count);
        Assert.DoesNotContain(stale, w => w.WorktreeId == tracked.WorktreeId);
    }

    private static string WorktreeSettings() => Aw.Sindri.Core.Profile.WorktreeSettings.GitWorktree;

    private static async Task MergeIntoMain(WorktreeRig rig, params string[] branches)
    {
        foreach (var branch in branches)
        {
            _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "merge " + branch, branch);
        }
    }
}
