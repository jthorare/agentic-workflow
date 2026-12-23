using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// Clean squash-merged PR worktree sweep (issue 5336): when a worktree's bound PR is recorded as merged with its head commit sha, a clean worktree sitting on that exact commit is reclaimable and
/// removed by 'sindri worktree sweep --apply' (even though git ancestry does not see the squash merge), while an extra local commit after the merge or any dirty/untracked file keeps the tree.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WorktreeSquashSweepTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sweep_removes_a_clean_squash_merged_tree_whose_head_matches_the_merged_prs_head_commit()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var (made, head) = await SquashMerged(rig, "feat/squashed");
        // why: the manager gives every tree it makes an id
        rig.MergedHeads[made.WorktreeId!.Value.Value] = head;

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked);
        var preview = await rig.Sweep(human, apply: false);
        var applied = await rig.Sweep(human, apply: true);

        Assert.True(view.Merged);
        Assert.True(view.Reclaimable);
        _ = Assert.Single(preview.Value.Reclaimed);
        _ = Assert.Single(applied.Value.Reclaimed);
        Assert.Empty(applied.Value.Skipped);
        Assert.False(Directory.Exists(made.Path));
        Assert.Empty(await rig.Tracked());
    }

    [Fact]
    public async Task A_tree_somebody_else_removed_between_the_sweeps_read_and_its_remove_is_done_and_not_skipped()
    {
        using var rig = await WorktreeRig.Create();
        var (made, head) = await SquashMerged(rig, "feat/squashed-elsewhere");
        // why: the manager gives every tree it makes an id
        rig.MergedHeads[made.WorktreeId!.Value.Value] = head;
        var record = Assert.Single(await rig.Tracked());
        var gate = rig.Gate;
        rig.Gate = new GateWithHook(gate, async () =>
        {
            rig.Gate = gate;   // the sweep found the tree reclaimable and now asks for the gate: a person removes the tree first
            Assert.True((await rig.Removal.Remove(record, head, Token)).IsSuccess);
        });

        var applied = (await rig.Sweep(WorktreeRig.Human(), apply: true)).Value;

        Assert.Same(gate, rig.Gate);   // the hook ran
        Assert.Empty(applied.Reclaimed);
        Assert.Empty(applied.Skipped);
        Assert.Empty(await rig.Tracked());
    }

    // runs the hook before the first wait for the gate
    private sealed class GateWithHook(ICommandGate inner, Func<Task> before) : ICommandGate
    {
        private Func<Task>? _before = before;

        public CancellationToken Stopping => inner.Stopping;

        public async ValueTask<IDisposable?> Enter(CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _before, value: null) is { } hook)
            {
                await hook().ConfigureAwait(false);
            }

            return await inner.Enter(cancellationToken).ConfigureAwait(false);
        }
    }

    [Fact]
    public async Task Sweep_keeps_a_squash_merged_tree_that_has_an_extra_commit_after_the_merge()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var (made, mergedHead) = await SquashMerged(rig, "feat/squashed-extra");
        // why: the manager gives every tree it makes an id
        rig.MergedHeads[made.WorktreeId!.Value.Value] = mergedHead;
        await WorktreeRig.Commit(made.Path);

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked);
        var applied = await rig.Sweep(human, apply: true);

        Assert.False(view.Merged || view.Reclaimable);
        Assert.Empty(applied.Value.Reclaimed);
        Assert.True(Directory.Exists(made.Path));
        _ = Assert.Single(await rig.Tracked());
    }

    [Fact]
    public async Task Sweep_keeps_a_dirty_squash_merged_tree_even_at_the_merged_prs_head_commit()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var (made, mergedHead) = await SquashMerged(rig, "feat/squashed-dirty");
        // why: the manager gives every tree it makes an id
        rig.MergedHeads[made.WorktreeId!.Value.Value] = mergedHead;
        await File.WriteAllTextAsync(Path.Combine(made.Path, "untracked.txt"), "keep me", Token);

        var view = Assert.Single((await rig.List(human)).Value.Worktrees, w => w.Tracked);
        var applied = await rig.Sweep(human, apply: true);

        Assert.True(view.Dirty);
        Assert.False(view.Reclaimable);
        Assert.Empty(applied.Value.Reclaimed);
        Assert.True(Directory.Exists(made.Path));
        _ = Assert.Single(await rig.Tracked());
    }

    [Fact]
    public async Task Sweep_still_reclaims_git_merged_trees_when_pull_lookup_throws()
    {
        using var rig = await WorktreeRig.Create();
        var human = WorktreeRig.Human();
        var made = (await rig.Create(human, "feat/git-merged")).Value;
        await WorktreeRig.Commit(made.Path);
        _ = await rig.Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "merge", "--no-ff", "-q", "-m", "merge feat/git-merged", "feat/git-merged");
        rig.PullSource = new ThrowingPulls();

        var applied = await rig.Sweep(human, apply: true);

        Assert.True(applied.IsSuccess, applied.IsError ? applied.Error.Message : null);
        _ = Assert.Single(applied.Value.Reclaimed);
        Assert.False(Directory.Exists(made.Path));
        Assert.Empty(await rig.Tracked());
    }

    private static async Task<(WorktreeView Tree, string Head)> SquashMerged(WorktreeRig rig, string branch)
    {
        var made = (await rig.Create(WorktreeRig.Human(), branch)).Value;
        var head = await rig.SquashMerge(made.Path, branch, Token);
        return (made, head);
    }

    private sealed class ThrowingPulls : IWorktreePulls
    {
        public ValueTask<IReadOnlyDictionary<string, string>> States(IReadOnlyList<WorktreeView> worktrees, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("context db unavailable");

        public ValueTask<IReadOnlyDictionary<string, string>> MergedHeads(IReadOnlyList<ManagedWorktree> worktrees, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("context db unavailable");
    }
}
