using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Workflow.Effects;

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

    // issue 5446, case 1: git lists a worktree by its real path, and the '.claude/worktrees' scan read the folder through the profile's linked checkout path
    [Fact]
    public async Task An_untracked_tree_of_a_repo_the_profile_names_through_a_link_is_listed_once()
    {
        using var rig = await WorktreeRig.Create();
        var link = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(rig.Root)!)!, "demo-link");   // why: the root is <home>/aw-wt/demo, so the link sits in the home
        _ = Directory.CreateSymbolicLink(link, rig.Repo.Path);
        rig.RepoPath = link;   // a checkout path written into the profile by hand: Sindri's own repo check stores the real one
        var tree = Path.Combine(rig.Repo.Path, ".claude", "worktrees", "side");
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", "side", tree);

        var listed = await rig.List(WorktreeRig.Human());

        var row = Assert.Single(listed.Value.Worktrees);
        Assert.Equal((CanonicalPath.Of(tree), false, "side"), (row.Path, row.Tracked, row.Branch));
    }

    // issue 6199: a workflow's trees are in no record, so a person who names no repo must still be shown them
    [Fact]
    public async Task A_person_with_no_repo_named_sees_the_untracked_trees_of_every_profile_repo()
    {
        using var rig = await WorktreeRig.Create();
        var demo = Path.Combine(rig.Repo.Path, ".claude", "worktrees", "wf-demo");
        var other = Path.Combine(rig.Other.Path, ".claude", "worktrees", "wf-other");
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", "wf/demo", demo);
        _ = await rig.Other.Git("worktree", "add", "-q", "-b", "wf/other", other);

        var listed = await rig.List(new CallerContextBuilder().Human().Build());

        Assert.Equal(
            [(CanonicalPath.Of(demo), "demo", false), (CanonicalPath.Of(other), "other", false)],
            listed.Value.Worktrees.OrderBy(static w => w.Repo, StringComparer.Ordinal).Select(static w => (w.Path, w.Repo, w.Tracked)));
    }

    [Theory]
    [InlineData("wf/card-plan-build/3-2-build/work", "workflow:card-plan-build@3:2/build")]
    [InlineData("wf/fix-2/1-7-open_pr-1/work", "workflow:fix-2@1:7/open_pr-1")]
    [InlineData("wf/fix/2-1-build-3/work", "workflow:fix@2:1/build-3")]
    [InlineData("wf/demo", "")]
    [InlineData("wf/Fix/1-1-build/work", "")]
    public async Task An_untracked_row_names_the_run_and_step_its_branch_was_made_for(string branch, string owner)
    {
        using var rig = await WorktreeRig.Create();
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", branch, Path.Combine(rig.Repo.Path, ".claude", "worktrees", "step"));

        var listed = await rig.List(WorktreeRig.Human());

        Assert.Equal(owner, Assert.Single(listed.Value.Worktrees).Owner);
    }

    [Fact]
    public async Task Two_runs_of_one_workflow_are_each_named()
    {
        using var rig = await WorktreeRig.Create();
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", "wf/fix/1-1-build/work", Path.Combine(rig.Repo.Path, ".claude", "worktrees", "a"));
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", "wf/fix/1-2-build/work", Path.Combine(rig.Repo.Path, ".claude", "worktrees", "b"));

        var listed = await rig.List(WorktreeRig.Human());

        Assert.Equal(["workflow:fix@1:1/build", "workflow:fix@1:2/build"], listed.Value.Worktrees.Select(static w => w.Owner).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("switch", "-c", "feat/other")]
    [InlineData("switch", "--detach", "HEAD")]
    public async Task A_step_tree_taken_off_its_branch_has_no_known_owner(string verb, string flag, string target)
    {
        using var rig = await WorktreeRig.Create();
        var tree = Path.Combine(rig.Repo.Path, ".claude", "worktrees", "wf-fix-1-1-build");
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", "wf/fix/1-1-build/work", tree);
        _ = await rig.Repo.Git("-C", tree, verb, "-q", flag, target);

        var listed = await rig.List(WorktreeRig.Human());

        Assert.Empty(Assert.Single(listed.Value.Worktrees).Owner);
    }

    [Fact]
    public async Task A_profile_repo_that_cannot_be_read_does_not_hide_the_trees_of_nine_others()
    {
        using var rig = await WorktreeRig.Create();
        var made = new List<TempGitRepo>();
        for (var i = 0; i < 8; i++)
        {
            var repo = await TempGitRepo.Create();
            made.Add(repo);
            rig.MoreRepos.Add(new RepoEntry(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"more{i}"), repo.Path));
            _ = await repo.Git("worktree", "add", "-q", "-b", "wf/x", Path.Combine(repo.Path, ".claude", "worktrees", "wf-x"));
        }

        rig.MoreRepos.Add(new RepoEntry("gone", Path.Combine(rig.Root, "no-such-repo")));
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", "wf/demo", Path.Combine(rig.Repo.Path, ".claude", "worktrees", "wf-demo"));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var listed = await rig.List(new CallerContextBuilder().Human().Build());

        TestContext.Current.TestOutputHelper!.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"listed eleven repos in {clock.ElapsedMilliseconds} ms"));
        Assert.Equal(9, listed.Value.Worktrees.Count);
        made.ForEach(static r => r.Dispose());
    }

    // issue 5446, case 1 with every repo listed: the records of one repo name its checkout by two paths (made before and after the profile's path became a link), so the repo is scanned twice
    [Fact]
    public async Task An_untracked_tree_is_listed_once_when_the_records_of_its_repo_name_the_checkout_by_two_paths()
    {
        using var rig = await WorktreeRig.Create();
        var before = await rig.Create(WorktreeRig.Human(), "feat/before");
        var link = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(rig.Root)!)!, "demo-link");
        _ = Directory.CreateSymbolicLink(link, rig.Repo.Path);
        rig.RepoPath = link;
        var after = await rig.Create(WorktreeRig.Human(), "feat/after");
        var tree = Path.Combine(rig.Repo.Path, ".claude", "worktrees", "side");
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", "side", tree);

        var listed = await rig.List(new CallerContextBuilder().Human().Build());   // no repo named: every repo that has a tracked worktree

        Assert.True(before.IsSuccess && after.IsSuccess);
        Assert.Equal(2, (await rig.Tracked()).Select(static w => w.RepoRoot).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(3, listed.Value.Worktrees.Count);
        _ = Assert.Single(listed.Value.Worktrees, w => !w.Tracked);
    }

    // issue 5446, case 2: the repo's whole folder under the linked root is gone, not only the tree's own folder
    [Fact]
    public async Task A_tracked_tree_whose_repo_folder_under_a_linked_root_is_gone_is_not_listed_again_as_untracked()
    {
        using var rig = await WorktreeRig.Create();
        LinkRoot(rig);
        var made = await rig.Create(WorktreeRig.Human(), "feat/linked");
        Directory.Delete(rig.Root, recursive: true);   // <root>/demo and the tree in it; git still lists the tree, under its real path

        var listed = await rig.List(WorktreeRig.Human());

        var row = Assert.Single(listed.Value.Worktrees);
        Assert.Equal((made.Value.Path, true, true), (row.Path, row.Tracked, row.Missing));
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
