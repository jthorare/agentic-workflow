using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Worktrees;
using Aw.Sindri.Tests.Server;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What the collision radar's scanner logs (#5742): a worktree git can't read is named once per reason, not every 30 s.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeScannerTests
{
    private readonly ViewsHarness _v = new();
    private readonly FakeWorktreeRegistry _registry = new();
    private readonly FakeWorktreeChanges _changes = new();
    private readonly WorktreeChangeCache _cache = new();
    private readonly ListLogger<WorktreeScanner> _log = new();

    private static ManagedWorktree Tree(string name) =>
        new(A.Worktree(name).Value, "api", "/repos/api", "feat/" + name, "/w/" + name, "human", "base", "git_worktree", KnownInstants.Epoch);

    // a new scanner for each tick, as in serve: the service is scoped, so only the cache remembers
    private async Task<IReadOnlyList<ManagedWorktree>> Tick()
    {
        _v.Slice.Clock.Advance(TimeSpan.FromSeconds(30));
        return await new WorktreeScanner(_registry, _v.Views, new PresentFolders(), _changes, _cache, _log).Refresh(_v.Slice.Clock.GetUtcNow(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_tree_that_stays_unreadable_is_logged_once()
    {
        _registry.Seed(Tree("nostamp"));
        _registry.Seed(Tree("other"));

        for (var i = 0; i < 5; i++)
        {
            _ = await Tick();
        }

        Assert.Equal(2, _log.Lines.Count);
        _ = Assert.Single(_log.Lines, static l => l.Contains("/w/nostamp", StringComparison.Ordinal));
        _ = Assert.Single(_log.Lines, static l => l.Contains("/w/other", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_reason_and_a_failure_after_a_good_read_are_logged_again()
    {
        _registry.Seed(Tree("a"));
        _ = await Tick();   // no HEAD
        _ = await Tick();
        _ = _changes.With("/w/a", "h1", "src/a.cs").Failing("/w/a");
        _ = await Tick();   // another reason
        _registry.Seed(Tree("b"));
        _ = _changes.With("/w/b", "h1", "src/b.cs");
        _ = await Tick();   // b is read
        _ = _changes.With("/w/b", "h2", "src/b.cs").Failing("/w/b");
        _ = await Tick();   // and then it fails

        Assert.Equal("/w/a /w/a /w/b", string.Join(' ', _log.Lines.Select(static l => l.Split(' ')[2].TrimEnd(':'))));
    }

    private sealed class PresentFolders : IWorktreeInspector
    {
        public bool FolderExists(string path) => true;

        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public bool IsContained(string root, string path) => throw new NotSupportedException();

        public ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
