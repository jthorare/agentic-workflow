using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>#6005: a cached list answers from what was read before and starts no git; git runs behind it, one <see cref="IWorktreeStates.ReadNext"/> at a time.</summary>
[Lane(TestLane.Integration)]
public sealed class ListWorktreeCachedTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_cached_list_reads_no_tree_and_says_a_tree_nobody_read_yet_is_not_read()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(3);
        var git = new CountingInspector(rig.Inspector);
        rig.ListInspector = git;

        var listed = await rig.List(WorktreeRig.Human(), cached: true);

        Assert.Equal(0, git.Reads);
        Assert.All(listed.Value.Worktrees.Where(static w => w.Tracked), static w => Assert.True(w is { NotRead: true, Dirty: true, Reclaimable: false, ReadAt: null }));
        Assert.Equal(["demo"], listed.Value.PendingRepos!);
        Assert.Null(listed.Value.UnreadRepos);
        Assert.All(listed.Value.Worktrees.Where(static w => w.Tracked), static w => Assert.True(w.Pending));
    }

    [Fact]
    public async Task After_the_reads_behind_it_a_cached_list_serves_them_with_their_time_and_still_reads_nothing()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(3);
        var git = new CountingInspector(rig.Inspector);
        rig.ListInspector = git;
        _ = await rig.List(WorktreeRig.Human(), cached: true);
        for (var i = 0; i < 4; i++)   // three trees and one repo's untracked trees were asked for
        {
            await rig.States.ReadNext(Token);
        }

        var reads = git.Reads;
        var listed = await rig.List(WorktreeRig.Human(), cached: true);

        Assert.Equal(reads, git.Reads);
        Assert.All(listed.Value.Worktrees.Where(static w => w.Tracked), static w => Assert.True(w is { NotRead: false, ReadAt: not null }));
        Assert.Null(listed.Value.PendingRepos);
    }

    [Fact]
    public async Task A_fresh_list_is_remembered_for_the_next_cached_one()
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(1);
        _ = await rig.List(WorktreeRig.Human());

        var listed = await rig.List(WorktreeRig.Human(), cached: true);

        Assert.All(listed.Value.Worktrees.Where(static w => w.Tracked), static w => Assert.True(w is { Pending: false, NotRead: false, ReadAt: not null }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_write_to_the_registry_throws_the_remembered_tree_and_listing_away(bool adding)
    {
        using var rig = await WorktreeRig.Create();
        await rig.SeedTrackedWorktrees(1);
        _ = await rig.List(WorktreeRig.Human());
        var tree = (await rig.Tracked()).Single();
        var registry = new ForgettingWorktreeRegistry(new FakeWorktreeRegistry(), rig.States);

        _ = adding ? await registry.Add(tree, Token) : await registry.Remove(tree, Token);

        Assert.Null(rig.States.Read(tree, mergedHead: null));
        Assert.Null(rig.States.Untracked(tree.RepoRoot, new HashSet<string>(StringComparer.Ordinal)));
    }

    [Fact]
    public async Task A_tree_that_was_removed_is_gone_from_the_next_cached_list()
    {
        using var rig = await WorktreeRig.Create();
        var id = (await rig.Create(WorktreeRig.Human(), "feat/goes")).Value.WorktreeId!.Value.Value;   // why a real tree: git removes it, and a seeded record has only an empty folder
        var before = await rig.List(WorktreeRig.Human(), cached: true);
        Assert.Contains(before.Value.Worktrees, w => string.Equals(w.WorktreeId?.Value, id, StringComparison.Ordinal));
        await rig.States.ReadNext(Token);
        await rig.States.ReadNext(Token);

        Assert.True((await rig.Remove(WorktreeRig.Human(), id)).IsSuccess);
        var listed = await rig.List(WorktreeRig.Human(), cached: true);

        Assert.DoesNotContain(listed.Value.Worktrees, w => string.Equals(w.WorktreeId?.Value, id, StringComparison.Ordinal));
    }

    private sealed class CountingInspector(IWorktreeInspector inner) : IWorktreeInspector
    {
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _reads);
            return inner.Inspect(worktree, cancellationToken);
        }

        public ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _reads);
            return inner.Untracked(repoRoot, tracked, cancellationToken);
        }

        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => inner.IsBranchName(repoRoot, branch, cancellationToken);

        public bool IsContained(string root, string path) => inner.IsContained(root, path);

        public bool FolderExists(string path) => inner.FolderExists(path);

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => inner.Unpushed(worktree, cancellationToken);

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => inner.HeldBy(path, cancellationToken);

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => inner.StatusSummary(path, cancellationToken);

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => inner.HeadCommit(path, cancellationToken);
    }
}
