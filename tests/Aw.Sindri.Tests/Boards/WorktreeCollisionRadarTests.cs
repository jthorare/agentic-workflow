using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Worktrees;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The 'worktree-collision-radar' pass (#5511 PR 4): what it reads per tick, what it remembers, and the one 'collision.detected' event per overlap.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeCollisionRadarTests
{
    private const string Checkout = "/repos/api";

    private static readonly string[] _seven = ["a", "b", "c", "d", "e", "f", "g"];

    private readonly ViewsHarness _v = new();
    private readonly FakeWorktreeRegistry _registry = new();
    private readonly FakeWorktreeChanges _changes = new();
    private readonly FakeTrackedFiles _tracked = new FakeTrackedFiles().With(Checkout, "src/a.cs", "infra/envs/prod/backend.tf", "infra/envs/prod/main.tf");
    private readonly WorktreeChangeCache _cache = new();
    private readonly Folders _folders = new();
    private LeaseGrant? _grant;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ManagedWorktree Tree(string name, string root = Checkout) =>
        new(A.Worktree(name).Value, "api", root, "feat/" + name, "/w/" + name, "human", "base", "git_worktree", KnownInstants.Epoch);

    private async Task<Kernel.Result<ScheduledResult>> Tick()
    {
        _grant ??= await _v.Slice.HoldLease();
        _v.Slice.Clock.Advance(TimeSpan.FromSeconds(30));
        var scanner = new WorktreeScanner(_registry, _v.Views, _folders, _changes, _cache, NullLogger<WorktreeScanner>.Instance);
        var radar = new WorktreeCollisionRadar(scanner, _tracked, _v.Origins(), _cache, new WorktreeEvents(_v.Slice.Store, _v.Slice.Events), NullLogger<WorktreeCollisionRadar>.Instance);
        return await radar.Run(new ScheduledRun(_grant, _v.Slice.Clock.GetUtcNow()), Ct);
    }

    private IReadOnlyList<(string Key, string Payload)> Collisions() => [.. _v.Slice.Store.Events.Where(static e => e.Envelope.Type == EventTypes.CollisionDetected).Select(static e => (e.IdempotencyKey, e.Envelope.Payload))];

    private void Seed(string name, string stamp, params string[] files)
    {
        _registry.Seed(Tree(name));
        _ = _changes.With("/w/" + name, stamp, files);
    }

    [Fact]
    public async Task Two_ticks_over_the_same_overlap_record_one_event()
    {
        Seed("a", "h1", "src/a.cs");
        Seed("b", "h2", "src/a.cs", "src/b.cs");

        var first = await Tick();
        var second = await Tick();

        var (_, payload) = Assert.Single(Collisions());
        Assert.Contains("\"Warning\"", payload, StringComparison.Ordinal);
        Assert.Contains("src/a.cs", payload, StringComparison.Ordinal);
        Assert.False(first.Value.Idle);
        Assert.True(second.Value.Idle);
    }

    [Fact]
    public async Task A_changed_file_set_is_a_new_event_and_a_terraform_root_is_blocking()
    {
        Seed("a", "h1", "infra/envs/prod/main.tf");
        Seed("b", "h2", "infra/envs/prod/backend.tf");

        _ = await Tick();
        _ = _changes.With("/w/b", "h3", "infra/envs/prod/backend.tf", "infra/envs/prod/vars.tf");
        _ = await Tick();

        Assert.Equal(2, Collisions().Count);
        Assert.All(Collisions(), static c => Assert.Contains("\"Blocking\"", c.Payload, StringComparison.Ordinal));
        Assert.All(Collisions(), static c => Assert.Contains("infra/envs/prod", c.Payload, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_tick_looks_at_five_trees_at_most_and_the_next_one_reaches_the_rest()
    {
        foreach (var name in new[] { "a", "b", "c", "d", "e", "f", "g" })
        {
            Seed(name, "h-" + name, "src/" + name + ".cs");
        }

        _ = await Tick();
        var afterFirst = _changes.Fingerprints;
        _ = await Tick();

        Assert.Equal((5, 7), (afterFirst, _changes.Reads.Distinct(StringComparer.Ordinal).Count()));
    }

    [Fact]
    public async Task A_tree_with_the_same_stamp_is_not_read_again_until_the_scan_is_old()
    {
        Seed("a", "h1", "src/a.cs");
        Seed("b", "h2", "src/a.cs");

        _ = await Tick();
        _ = await Tick();
        var cached = _changes.Reads.Count;
        _v.Slice.Clock.Advance(WorktreeScanner.MaxAge);
        _ = await Tick();

        Assert.Equal((2, 4), (cached, _changes.Reads.Count));
    }

    [Fact]
    public async Task A_moved_stamp_reads_the_tree_again()
    {
        Seed("a", "h1", "src/a.cs");
        Seed("b", "h2", "src/b.cs");
        _ = await Tick();

        _ = _changes.With("/w/b", "h3", "src/a.cs");
        _ = await Tick();

        _ = Assert.Single(Collisions());
    }

    [Fact]
    public async Task Bad_data_skips_that_tree_and_never_fails_the_pass()
    {
        Seed("a", "h1", "src/a.cs");
        Seed("b", "h2", "src/a.cs");
        Seed("broken", "h3", "src/a.cs");
        _ = _changes.Failing("/w/broken");
        _registry.Seed(Tree("nostamp"));   // git can't read its HEAD
        _registry.Seed(Tree("gone"));
        _folders.Gone.Add("/w/gone");
        _registry.Seed(Tree("x") with { Ref = "not-an-id" });

        var result = await Tick();

        Assert.True(result.IsSuccess);
        var (key, _) = Assert.Single(Collisions());
        Assert.DoesNotContain(A.Worktree("broken").Value, key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Five_trees_that_fail_do_not_starve_two_healthy_ones()
    {
        // why: the five failing trees are the five whose ids sort first, so without a refreshed check time they would take every slot of every tick
        var names = _seven.OrderBy(static n => A.Worktree(n).Value, StringComparer.Ordinal).ToList();
        foreach (var name in names.Take(5))
        {
            _registry.Seed(Tree(name));   // no stamp: git can't read its HEAD
        }

        foreach (var name in names.Skip(5))
        {
            Seed(name, "h-" + name, "src/a.cs");
        }

        _ = await Tick();
        _ = await Tick();

        _ = Assert.Single(Collisions());
    }

    [Fact]
    public async Task A_tree_that_fails_after_a_good_scan_keeps_its_old_files()
    {
        Seed("a", "h1", "src/a.cs");
        Seed("b", "h2", "src/a.cs");
        _ = await Tick();
        _ = _changes.With("/w/b", "h9", "src/a.cs").Failing("/w/b");
        _ = await Tick();

        _ = Assert.Single(Collisions());
        Assert.Equal(["src/a.cs"], _cache.Get(A.Worktree("b").Value)!.Files);
    }

    [Fact]
    public async Task A_reclaimable_tree_is_not_read()
    {
        Seed("a", "h1", "src/a.cs");
        Seed("b", "h2", "src/a.cs");
        var b = A.Worktree("b");
        await _v.Fold(EventTypes.WorktreeTracked, new WorktreeTracked(b, "Acme/api", "/w/b", "feat/b", Session: null, Card: null, PrimaryPr: null));
        await _v.Fold(EventTypes.BoardPrClosed, new BoardPrClosed("Acme/api#1", Merged: null, BoardPrCloseReason.Binding, [b]));

        _ = await Tick();

        Assert.Empty(Collisions());
        Assert.DoesNotContain("/w/b", _changes.Reads, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_missing_registry_and_one_tree_record_nothing()
    {
        Assert.True((await Tick()).Value.Idle);

        Seed("a", "h1", "src/a.cs");
        Assert.True((await Tick()).Value.Idle);
        Assert.Empty(Collisions());
    }

    [Fact]
    public async Task Trees_of_two_repos_never_pair()
    {
        _registry.Seed(Tree("a"));
        _registry.Seed(Tree("b", "/repos/web"));
        _ = _changes.With("/w/a", "h1", "src/a.cs").With("/w/b", "h2", "src/a.cs");

        _ = await Tick();

        Assert.Empty(Collisions());
    }

    private sealed class Folders : IWorktreeInspector
    {
        public HashSet<string> Gone { get; } = new(StringComparer.Ordinal);

        public bool FolderExists(string path) => !Gone.Contains(path);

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
