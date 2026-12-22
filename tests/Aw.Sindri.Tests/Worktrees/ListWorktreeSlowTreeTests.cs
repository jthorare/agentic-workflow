using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// The list when git doesn't answer in a tree (issue 5497): each tree has its own time limit and a few are read at a time, so one slow tree costs the list its limit once and not the list itself.
/// A tree that was not read in time is listed as such and counts as having changes, never as clean.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ListWorktreeSlowTreeTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task The_list_of_12_trees_answers_when_git_never_answers_in_one_and_says_which_was_not_read()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(12);
        var stuck = Path.Combine(rig.Root, "feat-seed-7");
        rig.ListInspector = new SlowInspector(rig.Inspector, (path, _) => string.Equals(path, stuck, StringComparison.Ordinal) ? new TaskCompletionSource().Task : Task.CompletedTask);
        rig.Limits = new WorktreeReadLimits(TimeSpan.FromMilliseconds(300), Whole: TimeSpan.FromHours(1), Parallel: 4);

        var listed = await rig.List(WorktreeRig.Human()).AsTask().WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);

        var rows = listed.Value.Worktrees.Where(static w => w.Tracked).ToList();
        Assert.Equal(12, rows.Count);
        var unread = Assert.Single(rows, static w => w.NotRead);
        Assert.Equal(stuck, unread.Path);
        Assert.True(unread.Dirty, "a tree nobody could read must count as having changes");
        Assert.False(unread.Reclaimable);
        Assert.False(unread.Missing);
    }

    [Fact]
    public async Task The_list_reads_a_few_trees_at_a_time_and_never_more_than_its_limit()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(12);
        var gate = new Together(needed: 3);
        rig.ListInspector = new SlowInspector(rig.Inspector, (_, _) => gate.Enter());
        rig.Limits = new WorktreeReadLimits(TimeSpan.FromSeconds(10), Whole: TimeSpan.FromHours(1), Parallel: 3);

        var listed = await rig.List(WorktreeRig.Human()).AsTask().WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(listed.Value.Worktrees, static w => w.NotRead);
        Assert.Equal(3, gate.Most);
    }

    [Fact]
    public async Task The_list_has_one_limit_for_all_trees_together_so_a_git_that_answers_in_none_does_not_add_up()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(12);
        rig.ListInspector = new SlowInspector(rig.Inspector, static (_, _) => new TaskCompletionSource().Task);
        rig.Limits = new WorktreeReadLimits(PerTree: TimeSpan.FromHours(1), Whole: TimeSpan.FromSeconds(2), Parallel: 4);

        var listed = await rig.List(WorktreeRig.Human()).AsTask().WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.Equal(12, listed.Value.Worktrees.Count(static w => w is { Tracked: true, NotRead: true, Dirty: true, Reclaimable: false }));
    }

    [Fact]
    public async Task A_repo_whose_trees_never_answer_does_not_use_up_the_time_of_another_repo()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(12);
        await rig.SeedTrackedWorktrees(2, "other");
        rig.ListInspector = new SlowInspector(rig.Inspector, static (path, _) => path.Contains("feat-seed-", StringComparison.Ordinal) ? new TaskCompletionSource().Task : Task.CompletedTask);
        rig.Limits = new WorktreeReadLimits(PerTree: TimeSpan.FromHours(1), Whole: TimeSpan.FromSeconds(5), Parallel: 4);

        var listed = await rig.List(new CallerContextBuilder().Human().Build()).AsTask().WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);

        var rows = listed.Value.Worktrees.Where(static w => w.Tracked).ToList();
        Assert.Equal(14, rows.Count);
        Assert.All(rows, static w => Assert.Equal(w.Repo == "demo", w.NotRead));
    }

    [Fact]
    public async Task A_git_worktree_list_that_never_answers_costs_the_untracked_trees_and_no_tracked_one()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(3);
        rig.ListInspector = new SlowInspector(rig.Inspector, static (_, _) => Task.CompletedTask, untracked: static () => new TaskCompletionSource().Task);
        rig.Limits = new WorktreeReadLimits(PerTree: TimeSpan.FromSeconds(5), Whole: TimeSpan.FromSeconds(5), Parallel: 4);

        var listed = await rig.List(WorktreeRig.Human()).AsTask().WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.Equal(3, listed.Value.Worktrees.Count);
        Assert.DoesNotContain(listed.Value.Worktrees, static w => w.NotRead);
        Assert.Equal(["demo"], listed.Value.UntrackedNotRead!, StringComparer.Ordinal);   // the list never leaves them out without a word
    }

    [Fact]
    public async Task A_list_that_read_everything_names_no_repo_as_missing()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(1);

        Assert.Empty((await rig.List(WorktreeRig.Human())).Value.UntrackedNotRead!);
    }

    [Fact]
    public async Task A_second_try_reads_only_the_trees_and_the_repos_it_names()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(3);
        _ = await rig.Repo.Git("worktree", "add", "-q", "-b", "by-hand", Path.Combine(rig.Root, "by-hand"));
        var read = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var untracked = 0;
        rig.ListInspector = new SlowInspector(
            rig.Inspector,
            (path, _) =>
            {
                read.Enqueue(path);
                return Task.CompletedTask;
            },
            () =>
            {
                _ = Interlocked.Increment(ref untracked);
                return Task.CompletedTask;
            });
        var second = (await rig.Tracked()).Single(w => w.Path.EndsWith("feat-seed-2", StringComparison.Ordinal));

        var trees = (await rig.ListAgain(ids: [second.Ref, "wt_gone00000000"])).Value;

        Assert.Equal([second.Path], trees.Worktrees.Select(static w => w.Path), StringComparer.Ordinal);
        Assert.Equal([second.Path], read, StringComparer.Ordinal);
        Assert.Equal(0, untracked);

        var repos = (await rig.ListAgain(untrackedOf: ["demo"])).Value;

        Assert.Equal("by-hand", Assert.Single(repos.Worktrees).Branch);   // the tracked trees are still known as tracked, though none was read
        _ = Assert.Single(read);
    }

    [Fact]
    public async Task The_stale_list_keeps_a_tree_that_was_not_read()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(3);
        var stuck = Path.Combine(rig.Root, "feat-seed-2");
        rig.ListInspector = new SlowInspector(rig.Inspector, (path, _) => string.Equals(path, stuck, StringComparison.Ordinal) ? new TaskCompletionSource().Task : Task.CompletedTask);
        rig.Limits = new WorktreeReadLimits(PerTree: TimeSpan.FromSeconds(3), Whole: TimeSpan.FromHours(1), Parallel: 4);

        var listed = await rig.List(WorktreeRig.Human(), stale: true).AsTask().WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);

        var unread = Assert.Single(listed.Value.Worktrees, static w => w.Tracked);   // whether it can go is unknown, and the list must not hide that
        Assert.Equal((stuck, true), (unread.Path, unread.NotRead));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Remove_of_a_tree_the_list_did_not_read_checks_the_tree_itself(bool changed)
    {
        using var rig = await WorktreeRig.Create();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/unread")).Value;
        var note = Path.Combine(tree.Path, "note.txt");
        if (changed)
        {
            await File.WriteAllTextAsync(note, "work nobody saved", TestContext.Current.CancellationToken);
        }

        rig.ListInspector = new SlowInspector(rig.Inspector, static (_, _) => new TaskCompletionSource().Task);
        rig.Limits = new WorktreeReadLimits(TimeSpan.FromMilliseconds(300), Whole: TimeSpan.FromHours(1), Parallel: 4);
        var listed = await rig.List(WorktreeRig.Human()).AsTask().WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.True(Assert.Single(listed.Value.Worktrees, static w => w.Tracked).NotRead);

        var removed = await rig.Remove(WorktreeRig.Human(), tree.WorktreeId!.Value.Value);

        Assert.Equal(changed ? SindriErrors.WorktreeDirty.Code : null, removed.IsError ? removed.Error.Code : null);   // the list's guess decides nothing: a changed tree stays, a clean one goes
        Assert.Equal(changed, File.Exists(note));
        Assert.Equal(changed, Directory.Exists(tree.Path));
    }

    [Fact]
    public async Task Reading_a_tree_never_writes_its_index()
    {
        var ct = TestContext.Current.CancellationToken;
        using var rig = await WorktreeRig.Create();
        _ = await rig.Create(WorktreeRig.Human(), "feat/read");
        var record = Assert.Single(await rig.Tracked());
        var kept = Path.Combine(record.Path, "kept.txt");
        await File.WriteAllTextAsync(kept, "one", ct);
        _ = await GitProcess.Run(record.Path, ["add", "kept.txt"], ct);
        File.SetLastWriteTimeUtc(kept, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));   // same bytes, another time: a plain 'git status' would lock the index and write the new time into it
        var index = (await GitProcess.Run(record.Path, ["rev-parse", "--path-format=absolute", "--git-path", "index"], ct)).Output.Trim();
        var before = await File.ReadAllBytesAsync(index, ct);

        var state = await rig.Inspector.Inspect(record, ct);

        Assert.True(state.Dirty);
        Assert.Equal(before, await File.ReadAllBytesAsync(index, ct));
    }

    [Fact]
    public void A_tree_that_was_not_read_counts_as_having_changes_so_no_sweep_takes_it()
    {
        Assert.True(WorktreeState.Unread.Dirty);
        Assert.False(WorktreeState.Unread.Reclaimable);
        Assert.False(WorktreeState.Unread.Missing);
        Assert.False((WorktreeState.Unread with { Merged = true }).Reclaimable);
    }

    // lets a read through only in groups of 'needed': a list that reads one tree after another never gets past the first
    private sealed class Together(int needed)
    {
        private readonly Lock _lock = new();
        private TaskCompletionSource _full = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _inside;

        internal int Most { get; private set; }

        internal async Task Enter()
        {
            Task full;
            lock (_lock)
            {
                _inside++;
                Most = Math.Max(Most, _inside);
                full = _full.Task;
                if (_inside == needed)
                {
                    _full.SetResult();
                }
            }

            await full.ConfigureAwait(false);
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, TestContext.Current.CancellationToken).ConfigureAwait(false);   // why: holds the group together long enough for a fourth read to show up when the limit isn't kept
            lock (_lock)
            {
                if (--_inside == 0)
                {
                    _full = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }
            }
        }
    }

    // the real inspector, with a wait in front of each tree's state: a git that is slow, or that never answers
    private sealed class SlowInspector(IWorktreeInspector real, Func<string, CancellationToken, Task> wait, Func<Task>? untracked = null) : IWorktreeInspector
    {
        public async ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken)
        {
            await wait(worktree.Path, cancellationToken).ConfigureAwait(false);
            return await real.Inspect(worktree, cancellationToken).ConfigureAwait(false);
        }

        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => real.IsBranchName(repoRoot, branch, cancellationToken);

        public bool IsContained(string root, string path) => real.IsContained(root, path);

        public bool FolderExists(string path) => real.FolderExists(path);

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => real.Unpushed(worktree, cancellationToken);

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => real.HeldBy(path, cancellationToken);

        public async ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken)
        {
            await (untracked?.Invoke() ?? Task.CompletedTask).ConfigureAwait(false);
            return await real.Untracked(repoRoot, tracked, cancellationToken).ConfigureAwait(false);
        }

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => real.StatusSummary(path, cancellationToken);

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => real.HeadCommit(path, cancellationToken);
    }
}
