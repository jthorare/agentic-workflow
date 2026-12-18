using Aw.Context.Core.Records;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The 'board-pr-sweep' service keeping the tracked worktrees in step with the registry and the stored PR records (issue 5328): the backfill, the binding, the release of a removed tree, and
/// nothing recorded twice. The whole way from 'worktree create' over real git is <see cref="Worktrees.WorktreeTrackingFlowTests"/>.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardWorktreeWatchTests
{
    private const string Checkout = "/repos/api";

    private readonly SetRegistry _registry = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ManagedWorktree Tree(string name = "a", string branch = "feat/x", string root = Checkout, DateTimeOffset? madeAt = null) =>
        new(A.Worktree(name).Value, "api", root, branch, "/w/" + name, "human", "base", "git_worktree", madeAt ?? KnownInstants.Epoch);

    private Task<TrackingRig> Start(bool lease = true) => TrackingRig.Start(Checkout, _registry, lease);

    [Fact]
    public async Task A_registered_worktree_with_no_row_gets_one_and_a_repeated_tick_records_nothing()
    {
        _registry.Held.Add(Tree());
        var rig = await Start();

        var first = await rig.Tick();
        var second = await rig.Tick();

        var row = Assert.Single(await rig.Rows());
        Assert.Equal((A.Worktree("a"), "Acme/api", "/w/a", "feat/x"), (row.Id, row.Repo, row.Path, row.Branch));
        Assert.Equal([EventTypes.WorktreeTracked], rig.Types(), StringComparer.Ordinal);
        Assert.Equal((false, "ok: 1 worktree(s) tracked, 0 bound to a PR, 0 released"), (first.Idle, first.Summary));
        Assert.True(second.Idle);
    }

    [Fact]
    public async Task A_failed_revert_watch_is_the_ticks_error_and_worktrees_are_still_tracked_and_released()
    {
        _registry.Held.Add(Tree());
        var rig = await Start();
        _ = await rig.Tick();
        _registry.Held.Clear();
        _registry.Held.Add(Tree("b", "feat/y"));

        var result = await rig.Run(SindriErrors.InvalidInput.With("boom"));
        await rig.CatchUp();

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
        Assert.Equal(A.Worktree("b"), Assert.Single(await rig.Rows()).Id);
        Assert.Equal([EventTypes.WorktreeTracked, EventTypes.WorktreeReleased, EventTypes.WorktreeTracked], rig.Types(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_worktree_found_by_the_backfill_binds_to_its_open_pr_in_the_same_run()
    {
        _registry.Held.Add(Tree());
        var rig = await Start();
        await rig.Stored(7, RecordState.Draft);

        _ = await rig.Tick();
        _ = await rig.Tick();

        Assert.Equal("acme/api#7", Assert.Single(await rig.Rows()).PrimaryPr);
        Assert.Equal([EventTypes.WorktreeTracked, EventTypes.WorktreePrBound], rig.Types(), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("stranger/api")]
    [InlineData(null)]
    public async Task A_forks_pr_with_the_same_branch_name_and_one_with_an_unknown_head_repo_do_not_bind(string? headRepo)
    {
        _registry.Held.Add(Tree());
        var rig = await Start();
        await rig.Stored(7, RecordState.Open, headRepo);
        _ = await rig.Tick();
        await rig.Stored(7, RecordState.Merged, headRepo);
        _ = await rig.Tick();

        var row = Assert.Single(await rig.Rows());
        Assert.Null(row.PrimaryPr);
        Assert.False(row.Reclaimable);
        Assert.Equal([EventTypes.WorktreeTracked], rig.Types(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_second_pr_of_the_branch_after_the_first_closed_takes_the_worktree_over_and_it_is_live_again()
    {
        _registry.Held.Add(Tree());
        var rig = await Start();
        await rig.Stored(7, RecordState.Open);
        _ = await rig.Tick();
        await rig.Stored(7, RecordState.Closed);
        _ = await rig.Tick();
        Assert.True(Assert.Single(await rig.Rows()).Reclaimable);

        await rig.Stored(9, RecordState.Open);
        _ = await rig.Tick();
        _ = await rig.Tick();
        var live = Assert.Single(await rig.Rows());
        await rig.Stored(9, RecordState.Merged);
        _ = await rig.Tick();

        Assert.Equal(("acme/api#9", false), (live.PrimaryPr, live.Reclaimable));
        Assert.True(Assert.Single(await rig.Rows()).Reclaimable);
        Assert.Equal(2, rig.Types().Count(static t => t == EventTypes.WorktreePrBound));
    }

    [Fact]
    public async Task A_second_pr_already_open_when_the_first_is_seen_closed_leaves_the_worktree_live()
    {
        _registry.Held.Add(Tree());
        var rig = await Start();
        await rig.Stored(7, RecordState.Open);
        _ = await rig.Tick();
        await rig.Stored(7, RecordState.Merged);
        await rig.Stored(9, RecordState.Open);

        var both = await rig.Tick();

        var row = Assert.Single(await rig.Rows());
        Assert.Equal(("acme/api#9", false), (row.PrimaryPr, row.Reclaimable));
        Assert.Equal("ok: 1 closed PR(s), 1 worktree(s) reclaimable, 0 worktree(s) tracked, 1 bound to a PR, 0 released", both.Summary);
    }

    [Fact]
    public async Task A_pr_that_is_open_again_makes_its_worktree_live_again()
    {
        _registry.Held.Add(Tree());
        var rig = await Start();
        await rig.Stored(7, RecordState.Open);
        _ = await rig.Tick();
        await rig.Stored(7, RecordState.Closed);
        _ = await rig.Tick();

        await rig.Stored(7, RecordState.Open);
        _ = await rig.Tick();

        var row = Assert.Single(await rig.Rows());
        Assert.Equal(("acme/api#7", false), (row.PrimaryPr, row.Reclaimable));
    }

    [Fact]
    public async Task A_worktree_gone_from_the_registry_loses_its_row_but_a_registry_that_cannot_be_read_drops_none()
    {
        _registry.Held.AddRange([Tree(), Tree("b", "feat/b")]);
        var rig = await Start();
        _ = await rig.Tick();

        _registry.Unreadable = true;
        _ = await rig.Tick();
        Assert.Equal(2, (await rig.Rows()).Count);

        _registry.Unreadable = false;
        _ = _registry.Held.RemoveAll(static w => w.Path == "/w/a");
        _ = await rig.Tick();
        Assert.Equal(A.Worktree("b"), Assert.Single(await rig.Rows()).Id);

        _registry.Held.Clear();
        _ = await rig.Tick();
        Assert.Empty(await rig.Rows());
    }

    [Fact]
    public async Task A_tree_made_again_at_the_same_path_is_tracked_again()
    {
        _registry.Held.AddRange([Tree(), Tree("b", "feat/b")]);
        var rig = await Start();
        _ = await rig.Tick();
        _ = _registry.Held.RemoveAll(static w => w.Path == "/w/a");
        _ = await rig.Tick();

        _registry.Held.Add(Tree(branch: "feat/again", madeAt: rig.Slice.Clock.GetUtcNow()));
        _ = await rig.Tick();

        Assert.Equal("feat/again", (await rig.Rows()).Single(static r => r.Id == A.Worktree("a")).Branch);
    }

    [Fact]
    public async Task The_command_and_the_service_racing_record_one_event()
    {
        _registry.Held.Add(Tree());
        var rig = await Start();

        await rig.Tracking.Track(Tree(), Ct);   // the views don't have it yet when the service runs
        var run = await rig.Run();
        await rig.Tracking.Track(Tree(), Ct);

        Assert.True(run.Idle);
        Assert.Equal([EventTypes.WorktreeTracked], rig.Types(), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refused_append_and_a_missing_lease_do_not_fail_the_caller_and_the_next_run_records_the_worktree()
    {
        _registry.Held.Add(Tree());
        var rig = await Start(lease: false);
        await rig.Tracking.Track(Tree(), Ct);   // no lease
        await rig.Hold();
        rig.Slice.Store.FailAppend = static _ => SindriErrors.InvalidInput.With("boom");
        await rig.Tracking.Track(Tree(), Ct);
        Assert.Empty(rig.Types());

        rig.Slice.Store.FailAppend = null;
        _ = await rig.Tick();

        _ = Assert.Single(await rig.Rows());
    }

    [Fact]
    public async Task A_checkout_with_no_usable_origin_is_not_tracked()
    {
        _registry.Held.Add(Tree(root: "/repos/local"));
        var rig = await Start();

        await rig.Tracking.Track(Tree(root: "/repos/local"), Ct);
        _ = await rig.Tick();

        Assert.Empty(rig.Types());
    }

    [Fact]
    public async Task Views_that_are_stalled_record_nothing()
    {
        _registry.Held.Add(Tree());
        var rig = await Start();
        rig.Stall();

        _ = await rig.Run();

        Assert.Empty(rig.Types());
    }
}
