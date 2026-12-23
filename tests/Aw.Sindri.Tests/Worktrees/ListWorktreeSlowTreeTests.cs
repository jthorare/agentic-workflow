using System.Collections.Concurrent;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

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
        rig.Clock = new CountingClock();
        await rig.SeedTrackedWorktrees(12);
        var stuck = Path.Combine(rig.Root, "feat-seed-7");
        var stall = new Stall((CountingClock)rig.Clock);
        // Spawning real Git for the other eleven would only make them slow; they answer at once.
        rig.ListInspector = new SlowInspector(
            rig.Inspector,
            (path, token) => string.Equals(path, stuck, StringComparison.Ordinal) ? stall.Never(token) : stall.Answer(),
            untracked: _ => stall.Answer(),
            ready: new WorktreeState(Exists: true, Dirty: false, Merged: false));
        rig.Limits = new WorktreeReadLimits(TimeSpan.FromMilliseconds(300), Whole: TimeSpan.FromHours(1), Parallel: 4);
        var listing = rig.List(WorktreeRig.Human()).AsTask();

        var listed = await stall.LetTheLimitPass(listing, rig.Limits.PerTree, stuckReads: 1, quickReads: 12);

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
        Assert.Null(listed.Value.UnreadRepos);
        Assert.Equal(3, gate.Most);
    }

    [Fact]
    public async Task The_list_has_one_limit_for_all_trees_together_so_a_git_that_answers_in_none_does_not_add_up()
    {
        using var rig = await WorktreeRig.Create();
        rig.Clock = new CountingClock();
        await rig.SeedTrackedWorktrees(12);
        var stall = new Stall((CountingClock)rig.Clock);
        rig.ListInspector = new SlowInspector(rig.Inspector, (_, token) => stall.Never(token));
        rig.Limits = new WorktreeReadLimits(PerTree: TimeSpan.FromHours(1), Whole: TimeSpan.FromSeconds(2), Parallel: 4);

        var listed = await stall.LetTheLimitPass(rig.List(WorktreeRig.Human()).AsTask(), rig.Limits.Whole, stuckReads: 4);

        Assert.Equal(12, listed.Value.Worktrees.Count(static w => w is { Tracked: true, NotRead: true, Dirty: true, Reclaimable: false }));
    }

    [Fact]
    public async Task A_repo_whose_trees_never_answer_does_not_use_up_the_time_of_another_repo()
    {
        using var rig = await WorktreeRig.Create();
        rig.Clock = new CountingClock();
        await rig.SeedTrackedWorktrees(12);
        await rig.SeedTrackedWorktrees(2, "other");
        var stall = new Stall((CountingClock)rig.Clock);
        rig.ListInspector = new SlowInspector(
            rig.Inspector,
            (path, token) => path.Contains("feat-seed-", StringComparison.Ordinal) ? stall.Never(token) : stall.Answer(),
            untracked: _ => stall.Answer(),
            ready: new WorktreeState(Exists: true, Dirty: false, Merged: false));
        rig.Limits = new WorktreeReadLimits(PerTree: TimeSpan.FromHours(1), Whole: TimeSpan.FromSeconds(5), Parallel: 4);

        var listing = rig.List(new CallerContextBuilder().Human().Build()).AsTask();

        // other's two trees and both repos' scans answer while demo's reads are stuck and before any of the limit has passed
        var listed = await stall.LetTheLimitPass(listing, rig.Limits.Whole, stuckReads: 2, quickReads: 4);

        var rows = listed.Value.Worktrees.Where(static w => w.Tracked).ToList();
        Assert.Equal(14, rows.Count);
        Assert.All(rows, static w => Assert.Equal(w.Repo == "demo", w.NotRead));
    }

    [Fact]
    public async Task A_git_worktree_list_that_never_answers_costs_the_untracked_trees_and_no_tracked_one()
    {
        using var rig = await WorktreeRig.Create();
        rig.Clock = new CountingClock();
        await rig.SeedTrackedWorktrees(3);
        var stall = new Stall((CountingClock)rig.Clock);
        rig.ListInspector = new SlowInspector(rig.Inspector, (_, _) => stall.Answer(), untracked: stall.Never, ready: new WorktreeState(Exists: true, Dirty: false, Merged: false));
        rig.Limits = new WorktreeReadLimits(PerTree: TimeSpan.FromSeconds(5), Whole: TimeSpan.FromSeconds(5), Parallel: 4);
        var listing = rig.List(WorktreeRig.Human()).AsTask();

        var listed = await stall.LetTheLimitPass(listing, rig.Limits.PerTree, stuckReads: 1, quickReads: 3);

        Assert.Equal(3, listed.Value.Worktrees.Count);
        Assert.Equal("demo", Assert.Single(listed.Value.UnreadRepos!));
        Assert.DoesNotContain(listed.Value.Worktrees, static w => w.NotRead);
    }

    [Fact]
    public async Task The_stale_list_keeps_a_tree_that_was_not_read()
    {
        using var rig = await WorktreeRig.Create();
        rig.Clock = new CountingClock();
        await rig.SeedTrackedWorktrees(3);
        var stuck = Path.Combine(rig.Root, "feat-seed-2");
        var stall = new Stall((CountingClock)rig.Clock);
        rig.ListInspector = new SlowInspector(
            rig.Inspector,
            (path, token) => string.Equals(path, stuck, StringComparison.Ordinal) ? stall.Never(token) : stall.Answer(),
            untracked: _ => stall.Answer(),
            ready: new WorktreeState(Exists: true, Dirty: false, Merged: false));
        rig.Limits = new WorktreeReadLimits(PerTree: TimeSpan.FromSeconds(3), Whole: TimeSpan.FromHours(1), Parallel: 4);

        var listing = rig.List(WorktreeRig.Human(), stale: true).AsTask();

        var listed = await stall.LetTheLimitPass(listing, rig.Limits.PerTree, stuckReads: 1, quickReads: 3);

        var unread = Assert.Single(listed.Value.Worktrees, static w => w.Tracked);   // whether it can go is unknown, and the list must not hide that
        Assert.Equal((stuck, true), (unread.Path, unread.NotRead));
    }

    [Fact]
    public async Task A_quick_read_that_is_slow_to_return_is_still_listed_as_read()
    {
        using var rig = await WorktreeRig.Create();
        rig.Clock = new CountingClock();
        await rig.SeedTrackedWorktrees(3);
        var stuck = Path.Combine(rig.Root, "feat-seed-2");
        var stall = new Stall((CountingClock)rig.Clock);
        rig.ListInspector = new SlowInspector(
            rig.Inspector,
            async (path, token) =>
            {
                if (string.Equals(path, stuck, StringComparison.Ordinal))
                {
                    await stall.Never(token);
                }

                await stall.Answer();
                await Task.Delay(TimeSpan.FromMilliseconds(500), TimeProvider.System, TestContext.Current.CancellationToken);   // a loaded box: the read has been called and has not returned
            },
            untracked: _ => stall.Answer(),
            ready: new WorktreeState(Exists: true, Dirty: false, Merged: false));
        rig.Limits = new WorktreeReadLimits(PerTree: TimeSpan.FromSeconds(3), Whole: TimeSpan.FromHours(1), Parallel: 4);

        var listing = rig.List(WorktreeRig.Human()).AsTask();

        var listed = await stall.LetTheLimitPass(listing, rig.Limits.PerTree, stuckReads: 1, quickReads: 3);

        Assert.Equal(stuck, Assert.Single(listed.Value.Worktrees, static w => w.NotRead).Path);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Remove_of_a_tree_the_list_did_not_read_checks_the_tree_itself(bool changed)
    {
        using var rig = await WorktreeRig.Create();
        rig.Clock = new CountingClock();
        var tree = (await rig.Create(WorktreeRig.Human(), "feat/unread")).Value;
        var note = Path.Combine(tree.Path, "note.txt");
        if (changed)
        {
            await File.WriteAllTextAsync(note, "work nobody saved", TestContext.Current.CancellationToken);
        }

        var stall = new Stall((CountingClock)rig.Clock);
        rig.ListInspector = new SlowInspector(rig.Inspector, (_, token) => stall.Never(token), untracked: _ => stall.Answer());
        rig.Limits = new WorktreeReadLimits(TimeSpan.FromMilliseconds(300), Whole: TimeSpan.FromHours(1), Parallel: 4);
        var listed = await stall.LetTheLimitPass(rig.List(WorktreeRig.Human()).AsTask(), rig.Limits.PerTree, stuckReads: 1, quickReads: 1);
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

    // Reads that never answer, and reads that answer. The list's limit runs on the rig's fake clock. A read that answers returns only once every read
    // that has started has its timer on that clock, and the limit passes only once the timers of the reads that answer are gone: a quick read
    // that has been called but has not returned would otherwise run out of time with the stuck ones.
    private sealed class Stall(CountingClock clock)
    {
        private readonly ConcurrentQueue<CancellationToken> _stuck = new();
        private int _started;

        internal Task Never(CancellationToken token)
        {
            _ = Interlocked.Increment(ref _started);
            _stuck.Enqueue(token);
            return new TaskCompletionSource().Task;
        }

        internal async Task Answer()
        {
            _ = Interlocked.Increment(ref _started);
            using var patience = new CancellationTokenSource(_patience, TimeProvider.System);
            while (clock.Made < Volatile.Read(ref _started))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, patience.Token).ConfigureAwait(false);
            }
        }

        internal async Task<T> LetTheLimitPass<T>(Task<T> listing, TimeSpan limit, int stuckReads, int quickReads = 0)
        {
            using var patience = new CancellationTokenSource(_patience, TimeProvider.System);
            while (_stuck.Count < stuckReads || (quickReads > 0 && (clock.Made < quickReads + stuckReads || clock.Gone < quickReads)))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, patience.Token).ConfigureAwait(false);
            }

            // why in a loop: a read starts before the list arms its timer; the list cancels a read once its limit is over
            while (!_stuck.All(static t => t.IsCancellationRequested))
            {
                clock.Advance(limit);
                await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, patience.Token).ConfigureAwait(false);
            }

            return await listing.WaitAsync(_patience, TimeProvider.System, TestContext.Current.CancellationToken).ConfigureAwait(false);
        }
    }

    // The fake clock, counting the timers made on it and the ones thrown away: the list makes one per read and drops it when the read ends.
    private sealed class CountingClock : TimeProvider
    {
        private readonly FakeTimeProvider _fake = new();
        private int _made;
        private int _gone;

        internal int Made => Volatile.Read(ref _made);

        internal int Gone => Volatile.Read(ref _gone);

        public override TimeZoneInfo LocalTimeZone => _fake.LocalTimeZone;

        public override long TimestampFrequency => _fake.TimestampFrequency;

        public override DateTimeOffset GetUtcNow() => _fake.GetUtcNow();

        public override long GetTimestamp() => _fake.GetTimestamp();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Counted(this, _fake.CreateTimer(callback, state, dueTime, period));
            _ = Interlocked.Increment(ref _made);
            return timer;
        }

        internal void Advance(TimeSpan by) => _fake.Advance(by);

        private void Threw() => _ = Interlocked.Increment(ref _gone);

        private sealed class Counted(CountingClock clock, ITimer timer) : ITimer
        {
            private int _over;

            public bool Change(TimeSpan dueTime, TimeSpan period) => timer.Change(dueTime, period);

            public void Dispose()
            {
                End();
                timer.Dispose();
            }

            public ValueTask DisposeAsync()
            {
                End();
                return timer.DisposeAsync();
            }

            private void End()
            {
                if (Interlocked.Exchange(ref _over, 1) == 0)
                {
                    clock.Threw();
                }
            }
        }
    }

    // Hold the first reads until the requested concurrency is reached. A serial list never opens the gate.
    private sealed class Together(int needed)
    {
        private readonly Lock _lock = new();
        private readonly TaskCompletionSource _full = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _inside;

        internal int Most { get; private set; }

        internal async Task Enter()
        {
            lock (_lock)
            {
                _inside++;
                Most = Math.Max(Most, _inside);
                if (_inside == needed)
                {
                    _ = _full.TrySetResult();
                }
            }

            await _full.Task.ConfigureAwait(false);
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, TestContext.Current.CancellationToken).ConfigureAwait(false);   // why: holds the group together long enough for a fourth read to show up when the limit isn't kept
            lock (_lock)
            {
                _inside--;
            }
        }
    }

    // the real inspector, with a wait in front of each tree's state: a git that is slow, or that never answers
    private sealed class SlowInspector(IWorktreeInspector real, Func<string, CancellationToken, Task> wait, Func<CancellationToken, Task>? untracked = null, WorktreeState? ready = null) : IWorktreeInspector
    {
        public async ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken)
        {
            await wait(worktree.Path, cancellationToken).ConfigureAwait(false);
            return ready ?? await real.Inspect(worktree, cancellationToken).ConfigureAwait(false);
        }

        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => real.IsBranchName(repoRoot, branch, cancellationToken);

        public bool IsContained(string root, string path) => real.IsContained(root, path);

        public bool FolderExists(string path) => real.FolderExists(path);

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => real.Unpushed(worktree, cancellationToken);

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => real.HeldBy(path, cancellationToken);

        public async ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken)
        {
            await (untracked?.Invoke(cancellationToken) ?? Task.CompletedTask).ConfigureAwait(false);
            return await real.Untracked(repoRoot, tracked, cancellationToken).ConfigureAwait(false);
        }

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => real.StatusSummary(path, cancellationToken);

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => real.HeadCommit(path, cancellationToken);
    }
}
