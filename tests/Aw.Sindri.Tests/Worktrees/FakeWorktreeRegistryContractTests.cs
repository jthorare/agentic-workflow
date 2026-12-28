using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.SweepWorktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Worktrees;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Worktrees;

[Lane(TestLane.Unit)]
public sealed class FakeWorktreeRegistryContractTests : WorktreeRegistryContract
{
    protected override (IWorktreeRegistry Registry, string Path, Action Damage, Action Restore) CreateRegistry()
    {
        var fake = new FakeWorktreeRegistry();
        return (fake, fake.Path, () => fake.Damage(), fake.Restore);
    }

    [Fact]
    public async Task Sweep_aborts_immediately_with_SND_WT_009_when_registry_becomes_unusable_mid_sweep()
    {
        var ct = TestContext.Current.CancellationToken;
        var first = Sample("wt_000000000001", "feat/one") with { Path = "/wt/demo/feat-one" };
        var second = Sample("wt_000000000002", "feat/two") with { Path = "/wt/demo/feat-two" };
        var registry = new FakeWorktreeRegistry();
        registry.Seed(first, second);
        var removedPaths = new List<string>();
        var worktrees = new DamageAfterFirstRemove(registry, removedPaths);
        var caller = new CallerContextBuilder().Human().InRepo("demo").Build();
        var access = new WorktreeAccess(new FixedCallerContextAccessor(caller), new FixedProfile());
        var inspector = new AllReclaimableInspector();
        var tracking = new NoOpTracking();
        using var gate = new Features.Commands.CommandGateLock();
        var removal = new TrackedWorktreeRemoval(worktrees, registry, inspector, tracking, new Features.Commands.CommandGateAccess(gate, TimeProvider.System), new WorktreeRemovals(TimeProvider.System), new WorktreeCreations(TimeProvider.System));
        var service = new SweepWorktreesService(access, removal, registry, inspector, new NoOpPulls(), NullLogger<SweepWorktreesService>.Instance);

        var result = await service.Handle(new SweepWorktreesRequest(Repo: null, Apply: true), ct);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, result.Error.Code);
        Assert.Contains(registry.Path, result.Error.Message, StringComparison.Ordinal);
        Assert.Equal([first.Path], removedPaths);
    }

    private sealed class DamageAfterFirstRemove(FakeWorktreeRegistry registry, List<string> removedPaths) : ILaunchWorktrees
    {
        public ValueTask<Result<string>> BaseOf(string repo, string reference, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<WorktreeCheckout>> Ensure(WorktreeRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken)
        {
            removedPaths.Add(path);
            registry.Damage("damaged mid-sweep");
            return ValueTask.FromResult(Results.Ok());
        }

        public ValueTask<Result<Unit>> Reuse(string path, string branch, string baseCommit, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<string>> Root(string repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string> Strategy(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class AllReclaimableInspector : IWorktreeInspector
    {
        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public bool IsContained(string root, string path) => throw new NotSupportedException();

        public bool FolderExists(string path) => true;

        public ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new WorktreeState(Exists: true, Dirty: false, Merged: true));

        public ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => ValueTask.FromResult(string.Empty);

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

        public ValueTask<IReadOnlyList<string>?> Ignored(string path, CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<string>?>([]);
    }

    private sealed class NoOpPulls : IWorktreePulls
    {
        public ValueTask<IReadOnlyDictionary<string, string>> States(IReadOnlyList<WorktreeView> worktrees, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(StringComparer.Ordinal));

        public ValueTask<IReadOnlyDictionary<string, string>> MergedHeads(IReadOnlyList<ManagedWorktree> worktrees, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(StringComparer.Ordinal));
    }

    private sealed class NoOpTracking : IWorktreeTracking
    {
        public ValueTask Track(ManagedWorktree worktree, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask Release(ManagedWorktree worktree, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    private sealed class FixedProfile : IApprovedProfile
    {
        private static readonly LoadedProfile _profile = new(
            new SindriProfile(1, "thor", Repos: [new RepoEntry("demo", "/repos/demo")]), ProfileHash.From(new string('a', 64)), "/home/profile.yaml");

        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(_profile);
    }
}
