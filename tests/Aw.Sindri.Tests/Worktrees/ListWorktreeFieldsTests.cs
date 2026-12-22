using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// The list's four extra fields (issue 5042) over a real git repo: the cap on the list, and per row the measured size, the PR state and the live session. Each is null when its
/// source has nothing, and the list answers while a folder is still being measured.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ListWorktreeFieldsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void Live(WorktreeRig rig, string id, string cwd) =>
        rig.Sessions.Publish(new SessionSnapshot(
            [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From(id)), 1, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch) { Cwd = cwd }], [], [], KnownInstants.Epoch));

    private static WorktreeView Row(ListWorktreesResponse list, string path) => Assert.Single(list.Worktrees, w => string.Equals(w.Path, path, StringComparison.Ordinal));

    // the worktree root becomes a link to a folder on "another disk", so a record's path and its real path differ; call it before the first create
    private static void LinkRoot(WorktreeRig rig)
    {
        var parent = Path.GetDirectoryName(rig.Root)!;   // why: the root is <home>/aw-wt/demo
        var disk = Path.Combine(Path.GetDirectoryName(parent)!, "disk");   // why: <home>/aw-wt has a parent, the home
        _ = Directory.CreateDirectory(disk);
        _ = Directory.CreateSymbolicLink(parent, disk);
    }

    [Fact]
    public async Task The_list_names_the_cap_and_a_row_no_source_knows_has_three_null_fields()
    {
        using var rig = await WorktreeRig.Create();
        _ = await rig.Create(WorktreeRig.Human(), "feat/plain");

        var listed = await rig.List(WorktreeRig.Human());

        Assert.Equal(WorktreeNames.PerRepoCap, listed.Value.Cap);
        var row = Assert.Single(listed.Value.Worktrees, w => w.Tracked);
        Assert.Null(row.DiskBytes);
        Assert.Null(row.PrState);
        Assert.Null(row.Session);
    }

    [Fact]
    public async Task A_row_carries_its_measured_size_its_pr_state_and_the_session_working_in_it()
    {
        using var rig = await WorktreeRig.Create();
        var made = await rig.Create(WorktreeRig.Human(), "feat/login");
        var other = await rig.Create(WorktreeRig.Human(), "feat/other");
        rig.Sizes[made.Value.Path] = 4_294_967_296L;
        rig.PrStates[made.Value.Path] = "open";
        Live(rig, "s-1", Path.Combine(made.Value.Path, "src"));

        var listed = await rig.List(WorktreeRig.Human());

        var row = Row(listed.Value, made.Value.Path);
        Assert.Equal(4_294_967_296L, row.DiskBytes);
        Assert.Equal("open", row.PrState);
        Assert.Equal("claude-code/s-1", row.Session);
        var quiet = Row(listed.Value, other.Value.Path);
        Assert.Null(quiet.DiskBytes);
        Assert.Null(quiet.PrState);
        Assert.Null(quiet.Session);
    }

    [Fact]
    public async Task A_worktree_whose_folder_is_gone_has_no_size_and_no_session()
    {
        using var rig = await WorktreeRig.Create();
        var made = await rig.Create(WorktreeRig.Human(), "feat/gone");
        rig.Sizes[made.Value.Path] = 10;
        Live(rig, "s-1", made.Value.Path);
        Directory.Delete(made.Value.Path, recursive: true);

        var listed = await rig.List(WorktreeRig.Human());

        var row = Row(listed.Value, made.Value.Path);
        Assert.True(row.Missing);
        Assert.Null(row.DiskBytes);
        Assert.Null(row.Session);
    }

    [Fact]
    public async Task A_session_in_the_real_folder_of_a_tree_under_a_linked_root_is_the_tracked_rows()
    {
        using var rig = await WorktreeRig.Create();
        LinkRoot(rig);
        var made = await rig.Create(WorktreeRig.Human(), "feat/linked");
        var real = CanonicalPath.Of(made.Value.Path);
        Live(rig, "s-1", Path.Combine(real, "src"));   // a process reports its real working folder

        var listed = await rig.List(WorktreeRig.Human());

        Assert.NotEqual(real, made.Value.Path, StringComparer.Ordinal);
        Assert.Equal("claude-code/s-1", Row(listed.Value, made.Value.Path).Session);   // the row keeps the registered path
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_tracked_tree_under_a_linked_root_is_not_listed_again_as_untracked(bool gone)
    {
        using var rig = await WorktreeRig.Create();
        LinkRoot(rig);
        var made = await rig.Create(WorktreeRig.Human(), "feat/linked");
        if (gone)
        {
            Directory.Delete(made.Value.Path, recursive: true);   // git still lists it, under its real path
        }

        var listed = await rig.List(WorktreeRig.Human());

        var row = Assert.Single(listed.Value.Worktrees);
        Assert.Equal((made.Value.Path, true, gone), (row.Path, row.Tracked, row.Missing));
    }

    [Fact]
    public async Task A_pr_read_that_throws_costs_the_pr_states_and_not_the_list()
    {
        using var rig = await WorktreeRig.Create();
        var made = await rig.Create(WorktreeRig.Human(), "feat/login");
        rig.Sizes[made.Value.Path] = 10;
        rig.PullSource = new BrokenPulls();

        var listed = await rig.List(WorktreeRig.Human());

        var row = Row(listed.Value, made.Value.Path);
        Assert.Null(row.PrState);
        Assert.Equal(10L, row.DiskBytes);
    }

    [Fact]
    public async Task The_list_answers_while_a_folder_is_still_being_measured()
    {
        using var rig = await WorktreeRig.Create();
        using var release = new ManualResetEventSlim();
        var cache = new WorktreeSizeCache(TimeProvider.System, (_, stop) =>
        {
            release.Wait(stop);
            return 42;
        });
        rig.SizeSource = cache;
        var made = await rig.Create(WorktreeRig.Human(), "feat/big");
        var measuring = cache.MeasureNext(Token).AsTask();   // the background loop: it waits for a folder, then for the walk this test holds

        var during = await rig.List(WorktreeRig.Human());
        var stillMeasuring = !measuring.IsCompleted;
        release.Set();
        await measuring;
        var after = await rig.List(WorktreeRig.Human());

        Assert.True(stillMeasuring);
        Assert.Null(Row(during.Value, made.Value.Path).DiskBytes);
        Assert.Equal(42L, Row(after.Value, made.Value.Path).DiskBytes);
    }

    private sealed class BrokenPulls : IWorktreePulls
    {
        public ValueTask<IReadOnlyDictionary<string, string>> States(IReadOnlyList<WorktreeView> worktrees, CancellationToken cancellationToken) => throw new InvalidOperationException("database is locked");

        public ValueTask<IReadOnlyDictionary<string, string>> MergedHeads(IReadOnlyList<ManagedWorktree> worktrees, CancellationToken cancellationToken) => throw new InvalidOperationException("database is locked");
    }
}
