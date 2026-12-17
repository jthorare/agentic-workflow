using Aw.Context.Core.Records;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Tests.Boards;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A merged PR frees its worktree (issue 5328), from the real 'worktree create' over a real git repo to the 'board-pr-sweep' service. No test here writes an event: 'worktree.tracked',
/// 'worktree.pr.bound', 'board.pr.closed' and 'worktree.released' all come from the code under test. A reclaimable row removes nothing: the sweep still keeps a dirty or unpushed tree.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeTrackingFlowTests
{
    private const string Branch = "feat/x";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<TrackingRig> Boards(WorktreeRig rig)
    {
        var boards = await TrackingRig.Start(rig.Repo.Path, rig.Registry);
        rig.Clock = boards.Slice.Clock;   // one clock: a tree is always made before its event is recorded
        rig.Tracking = boards.Tracking;
        return boards;
    }

    private static async Task<WorktreeView> Create(WorktreeRig rig)
    {
        var made = await rig.Create(WorktreeRig.Human(), Branch);
        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        return made.Value;
    }

    // The PR opens, the service binds it, the PR merges, the service releases the worktree.
    private static async Task OpenThenMerge(TrackingRig boards)
    {
        await boards.Stored(7, RecordState.Open);
        _ = await boards.Tick();
        await boards.Stored(7, RecordState.Merged);
        _ = await boards.Tick();
    }

    [Fact]
    public async Task A_created_worktree_binds_to_its_open_pr_and_turns_reclaimable_when_that_merges()
    {
        using var rig = await WorktreeRig.Create();
        var boards = await Boards(rig);

        var made = await Create(rig);
        await boards.CatchUp();
        var fresh = Assert.Single(await boards.Rows());
        await boards.Stored(7, RecordState.Open);
        _ = await boards.Tick();
        var bound = Assert.Single(await boards.Rows());
        await boards.Stored(7, RecordState.Merged);
        _ = await boards.Tick();
        var merged = Assert.Single(await boards.Rows());
        _ = await boards.Tick();

        Assert.Equal(made.WorktreeId!.Value, fresh.Id);
        Assert.Equal((made.Path, Branch), (fresh.Path, fresh.Branch));
        Assert.Null(fresh.PrimaryPr);
        Assert.Equal(("acme/api#7", false), (bound.PrimaryPr, bound.Reclaimable));
        Assert.Equal(("acme/api#7", true), (merged.PrimaryPr, merged.Reclaimable));
        Assert.Equal([EventTypes.WorktreeTracked, EventTypes.WorktreePrBound, EventTypes.BoardPrClosed], boards.Types(), StringComparer.Ordinal);
        Assert.True(Directory.Exists(made.Path));   // the row says it may go; nothing here removes it
    }

    [Fact]
    public async Task A_removed_worktree_loses_its_row_and_the_next_one_on_the_branch_gets_its_own()
    {
        using var rig = await WorktreeRig.Create();
        var boards = await Boards(rig);
        var first = await Create(rig);
        await boards.CatchUp();

        var removed = await rig.Remove(WorktreeRig.Human(), first.WorktreeId!.Value.Value);
        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.Message : null);
        await boards.CatchUp();
        Assert.Empty(await boards.Rows());

        boards.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await Create(rig);
        await boards.CatchUp();

        Assert.Equal(first.WorktreeId, second.WorktreeId);   // the id is the path's
        _ = Assert.Single(await boards.Rows());
        Assert.Equal([EventTypes.WorktreeTracked, EventTypes.WorktreeReleased, EventTypes.WorktreeTracked], boards.Types(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Sweep_apply_keeps_a_reclaimable_worktree_with_uncommitted_work_though_its_branch_is_merged()
    {
        using var rig = await WorktreeRig.Create();
        var boards = await Boards(rig);
        var made = await Create(rig);
        await WorktreeRig.Commit(made.Path);
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "merge", Branch);
        await File.WriteAllTextAsync(Path.Combine(made.Path, "wip.txt"), "wip", Ct);
        await boards.CatchUp();
        await OpenThenMerge(boards);
        Assert.True(Assert.Single(await boards.Rows()).Reclaimable);

        var kept = await rig.Sweep(WorktreeRig.Human(), apply: true);
        File.Delete(Path.Combine(made.Path, "wip.txt"));
        var swept = await rig.Sweep(WorktreeRig.Human(), apply: true);
        await boards.CatchUp();

        Assert.Empty(kept.Value.Reclaimed);
        Assert.Equal([made.WorktreeId], swept.Value.Reclaimed.Select(static w => w.WorktreeId));   // the same tree, clean: this is what the uncommitted file held back
        Assert.False(Directory.Exists(made.Path));
        Assert.Empty(await boards.Rows());
    }

    [Fact]
    public async Task Sweep_apply_keeps_a_reclaimable_worktree_with_a_commit_that_is_not_on_main()
    {
        using var rig = await WorktreeRig.Create();
        var boards = await Boards(rig);
        var made = await Create(rig);
        await WorktreeRig.Commit(made.Path);
        await boards.CatchUp();
        await OpenThenMerge(boards);
        Assert.True(Assert.Single(await boards.Rows()).Reclaimable);

        var sweep = await rig.Sweep(WorktreeRig.Human(), apply: true);

        Assert.Empty(sweep.Value.Reclaimed);
        Assert.True(Directory.Exists(made.Path));
    }
}
