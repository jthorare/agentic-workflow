using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.CreateWorktree;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Features.RemoveWorktree;
using Aw.Sindri.Features.SweepWorktrees;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// The worktree manager over the real adapters: two throwaway git repos the profile names 'demo' and 'other', a worktree root outside them, a registry file in a throwaway home. The caller is set per
/// service; a call names no repo (so it is the caller's own) unless the test gives one.
/// </summary>
internal sealed class WorktreeRig : IDisposable
{
    internal const string Launch1 = "LCH-00000000000000000000000000000001";
    internal const string Launch2 = "LCH-00000000000000000000000000000002";

    private readonly TempHome _home = new();
    private readonly FileWorktreeRegistry _registry;
    private readonly LaunchWorktrees _worktrees;

    private WorktreeRig(TempGitRepo repo, TempGitRepo other)
    {
        Repo = repo;
        Other = other;
        Root = Path.Combine(_home.Path, "aw-wt", "demo");
        RegistryFile = Path.Combine(_home.Path, "worktrees", "registry.json");
        _registry = new FileWorktreeRegistry(RegistryFile);
        var git = new GitWorktrees();
        SizeSource = new SetSizes(Sizes);
        GateLock = new Features.Commands.CommandGateLock();
        Gate = new Features.Commands.CommandGateAccess(GateLock, TimeProvider.System);
        _worktrees = new LaunchWorktrees(git, git, static _ => ValueTask.FromResult<WorktreeSettings?>(null), name => name == "AW_WORKTREE_ROOT" ? Path.Combine(_home.Path, "aw-wt", "demo") : null);
    }

    internal TempGitRepo Repo { get; }

    /// <summary>The profile's second repo, 'other'.</summary>
    internal TempGitRepo Other { get; }

    /// <summary>The checkout path the profile names for 'demo' when a test sets one (a link to <see cref="Repo"/>); the repo's own path otherwise.</summary>
    internal string? RepoPath { get; set; }

    /// <summary>Profile repos beside 'demo' and 'other' that a test adds.</summary>
    internal List<RepoEntry> MoreRepos { get; } = [];

    /// <summary>The repo's worktree root.</summary>
    internal string Root { get; }

    internal GitWorktreeInspector Inspector { get; } = new();

    /// <summary>The reasons of the last cleanup of ended runs, as the list reads them.</summary>
    internal EndedRunKept Kept { get; } = new();

    /// <summary>The inspector the list reads through when a test puts one in front of <see cref="Inspector"/> (issue 5497: a git that never answers); null for the real one.</summary>
    internal IWorktreeInspector? ListInspector { get; set; }

    /// <summary>The list's time limit a tree and how many it reads at a time.</summary>
    internal WorktreeReadLimits Limits { get; set; } = WorktreeReadLimits.Default;

    /// <summary>The worktrees the manager tracks.</summary>
    internal IWorktreeRegistry Registry => _registry;

    /// <summary>The one removal 'sindri worktree remove' and 'board_settle' share, over the rig's git repos.</summary>
    internal TrackedWorktreeRemoval Removal => new(new HookedWorktrees(this), _registry, RemovalInspector, Tracking, Gate, Removals, Creations);

    /// <summary>A file that appears in a tree while the removal checks it: after whoever called the removal looked, and before git deletes (issue 6140).</summary>
    internal string? LateFile { get; set; }

    private IWorktreeInspector RemovalInspector => LateFile is { } file ? new WritesWhileChecked(Inspector, file) : Inspector;

    /// <summary>The process-wide command gate, as the composed app has one.</summary>
    internal Features.Commands.CommandGateLock GateLock { get; }

    /// <summary>The gate as a handler takes it; a test may put one with a hook here.</summary>
    internal ICommandGate Gate { get; set; }

    /// <summary>The trees a remove is deleting; one per rig, as the app has one per process.</summary>
    internal WorktreeRemovals Removals { get; } = new(TimeProvider.System);

    /// <summary>The folders a create is making (issue 5975); one per rig, as the app has one per process.</summary>
    internal WorktreeCreations Creations { get; } = new(TimeProvider.System);

    /// <summary>Runs where 'git worktree remove' would start, with the folder and the token the remove gave git (issue 5497): a test waits here to hold a remove in its git step.</summary>
    internal Func<string, CancellationToken, Task>? BeforeGitRemove { get; set; }

    /// <summary>The folder sizes the list reads (issue 5042): the set ones of <see cref="Sizes"/> unless a test puts the real cache here.</summary>
    internal IWorktreeSizes SizeSource { get; set; }

    /// <summary>The sizes a test set, by path; a path that is not here has no size.</summary>
    internal Dictionary<string, long> Sizes { get; } = new(StringComparer.Ordinal);

    /// <summary>The PR states a test set, by worktree path.</summary>
    internal Dictionary<string, string> PrStates { get; } = new(StringComparer.Ordinal);

    /// <summary>The merged PR head commit shas a test set, by worktree id (issue 5336).</summary>
    internal Dictionary<string, string> MergedHeads { get; } = new(StringComparer.Ordinal);

    /// <summary>The PR states' source when a test replaces <see cref="PrStates"/>, or null.</summary>
    internal IWorktreePulls? PullSource { get; set; }

    /// <summary>Where <see cref="Registry"/> keeps its records.</summary>
    internal string RegistryFile { get; }

    /// <summary>The worktrees launches made, as the sweep goes over them; none until a test puts some here.</summary>
    internal ILocalWorktrees Local { get; set; } = new FixedLocalWorktrees(new LocalWorktreeSweep([], new Dictionary<string, string>(StringComparer.Ordinal), []));

    /// <summary>The time a new record gets.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>What create, remove and sweep tell about a tree (issue 5328): nothing is listening until a test puts the real one here.</summary>
    internal IWorktreeTracking Tracking { get; set; } = new NoTracking();

    /// <summary>The collector's snapshot the list reads; nothing is published until a test does.</summary>
    internal InMemorySessionSnapshot Sessions { get; } = new();

    /// <summary>The cached states a cached list reads, over the list's inspector as it is at the first use.</summary>
    internal WorktreeStateCache States => field ??= new(ListInspector ?? Inspector, Clock);

    internal static async Task<WorktreeRig> Create() => new(await TempGitRepo.Create(), await TempGitRepo.Create());

    internal static CallerContext Human() => new CallerContextBuilder().Human().InRepo("demo").Build();

    internal static CallerContext Session(string launch = Launch1, string repo = "demo") => new CallerContextBuilder().Launched(launch).InRepo(repo).Build();

    /// <summary>Quota checks folder existence, so empty directories suffice for the seeded records.</summary>
    internal async Task SeedTrackedWorktrees(int count, string repo = "demo")
    {
        var root = repo == "demo" ? Repo : Other;
        var token = TestContext.Current.CancellationToken;
        var baseCommit = await root.Git("rev-parse", "HEAD");
        var strategy = await _worktrees.Strategy(token);
        var owner = Human().Actor;
        for (var i = 1; i <= count; i++)
        {
            var branch = (repo == "demo" ? "feat/seed-" : "feat/" + repo + "-") + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var path = Path.Combine(Root, WorktreeNames.Slug(branch));
            _ = Directory.CreateDirectory(path);
            var row = new ManagedWorktree(WorktreeNames.IdOf(path), repo, root.Path, branch, path, owner, baseCommit, strategy, DateTimeOffset.UnixEpoch.AddSeconds(i));
            _ = (await _registry.Add(row, token)).Value;
        }
    }

    internal ValueTask<IReadOnlyList<ManagedWorktree>> Tracked() => _registry.List(TestContext.Current.CancellationToken);

    /// <summary>Wraps the rig's launch worktrees for a test that counts or fails a call; null uses them as they are.</summary>
    internal Func<ILaunchWorktrees, ILaunchWorktrees>? Decorate { get; set; }

    /// <summary>Wraps the rig's inspector for a test that counts or fakes a read; null uses it as it is.</summary>
    internal Func<IWorktreeInspector, IWorktreeInspector>? DecorateInspector { get; set; }

    /// <summary>The launch worktrees a test wraps, or the rig's own.</summary>
    internal ILaunchWorktrees Launch => Decorate?.Invoke(_worktrees) ?? _worktrees;

    internal ValueTask<Result<WorktreeView>> Create(CallerContext caller, string branch, string? issue = null, string? repo = null, string? from = null, bool reuseClean = false) =>
        CreateService(caller, DecorateInspector?.Invoke(Inspector) ?? Inspector).Handle(new CreateWorktreeRequest(branch, repo, issue, from, reuseClean), TestContext.Current.CancellationToken);

    /// <summary>A create whose caller the test can take away: <paramref name="caller"/>'s token is the request's (issue 5975).</summary>
    internal ValueTask<Result<WorktreeView>> Create(CallerContext caller, string branch, CancellationToken leaving) =>
        CreateService(caller, DecorateInspector?.Invoke(Inspector) ?? Inspector).Handle(new CreateWorktreeRequest(branch, Repo: null, Issue: null, Base: null, ReuseClean: false), leaving);

    private CreateWorktreeService CreateService(CallerContext caller, IWorktreeInspector inspector) =>
        new(Access(caller), Launch, inspector, Clock, new WorktreeCreateClaims(_registry, Tracking, inspector, Gate, Creations, Removals));

    /// <summary>Commits an empty commit on the repo's checked-out branch and answers its sha.</summary>
    internal async Task<string> CommitOnMain(string message)
    {
        _ = await Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", message);
        return await Repo.Git("rev-parse", "HEAD");
    }

    internal ValueTask<Result<ListWorktreesResponse>> List(CallerContext caller, bool stale = false, string? repo = null, bool cached = false) =>
        new ListWorktreesService(Access(caller), _registry, new WorktreeReads(ListInspector ?? Inspector, Limits, Clock, States, NullLogger<WorktreeReads>.Instance), SizeSource, PullSource ?? new SetPulls(PrStates, MergedHeads), new WorktreeFolders(Sessions, new FileRepoScanTree(_home.Path), Removals, Kept), NullLogger<ListWorktreesService>.Instance).Handle(new ListWorktreesRequest(repo, stale, cached), TestContext.Current.CancellationToken);

    internal ValueTask<Result<RemovedManagedWorktree>> Remove(CallerContext caller, string id) =>
        new RemoveWorktreeService(Access(caller), _registry, Removal).Handle(new RemoveWorktreeRequest(id), TestContext.Current.CancellationToken);

    internal ValueTask<Result<SweepWorktreesResponse>> Sweep(CallerContext caller, bool apply = false) =>
        new SweepWorktreesService(Access(caller), Removal, _registry, Inspector, PullSource ?? new SetPulls(PrStates, MergedHeads), Local, NullLogger<SweepWorktreesService>.Instance).Handle(new SweepWorktreesRequest(Repo: null, apply), TestContext.Current.CancellationToken);

    /// <summary>Commits an empty commit in a worktree.</summary>
    internal static Task Commit(string worktree) =>
        TempGitRepo.GitIn(worktree, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "work in " + Path.GetFileName(worktree));   // why: an empty commit with the same parent, message and second has the same sha, so two branches would share a tip

    /// <summary>Commits a file in <paramref name="worktreePath"/> and squash-merges <paramref name="branch"/> into the repo's main branch, returning the worktree's merged HEAD sha.</summary>
    internal async Task<string> SquashMerge(string worktreePath, string branch, CancellationToken cancellationToken)
    {
        await File.WriteAllTextAsync(Path.Combine(worktreePath, "squashed.txt"), "work", cancellationToken);
        await TempGitRepo.GitIn(worktreePath, "add", "squashed.txt");
        await TempGitRepo.GitIn(worktreePath, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "work in " + branch);
        var head = await TempGitRepo.GitOut(worktreePath, "rev-parse", "HEAD");
        _ = await Repo.Git("merge", "--squash", "-q", branch);
        _ = await Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", "squash " + branch);
        return head;
    }

    public void Dispose()
    {
        GateLock.Dispose();
        _registry.Dispose();
        _home.Dispose();
        Repo.Dispose();
        Other.Dispose();
    }

    private WorktreeAccess Access(CallerContext caller) => new(new FixedCallerContextAccessor(caller), new Approved(new LoadedProfile(
        new SindriProfile(1, "thor", Repos: [new RepoEntry("demo", RepoPath ?? Repo.Path), new RepoEntry("other", Other.Path), .. MoreRepos]), ProfileHash.From(new string('a', 64)), "/home/profile.yaml")));

    private sealed class SetSizes(Dictionary<string, long> sizes) : IWorktreeSizes
    {
        public long? Read(string path) => sizes.TryGetValue(path, out var bytes) ? bytes : null;

        public ValueTask MeasureNext(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    private sealed class SetPulls(Dictionary<string, string> states, Dictionary<string, string> mergedHeads) : IWorktreePulls
    {
        public ValueTask<IReadOnlyDictionary<string, string>> States(IReadOnlyList<WorktreeView> worktrees, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyDictionary<string, string>>(states);

        public ValueTask<IReadOnlyDictionary<string, string>> MergedHeads(IReadOnlyList<ManagedWorktree> worktrees, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyDictionary<string, string>>(mergedHeads);
    }

    // the real strategy, with the rig's hook in front of the remove
    private sealed class HookedWorktrees(WorktreeRig rig) : ILaunchWorktrees
    {
        public ValueTask<string> Strategy(CancellationToken cancellationToken) => rig._worktrees.Strategy(cancellationToken);

        public ValueTask<Result<WorktreeCheckout>> Ensure(WorktreeRequest request, CancellationToken cancellationToken) => rig._worktrees.Ensure(request, cancellationToken);

        public ValueTask<Result<string>> BaseOf(string repoRoot, string reference, CancellationToken cancellationToken) => rig._worktrees.BaseOf(repoRoot, reference, cancellationToken);

        public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken) => Remove(path, allowUnpushed: false, cancellationToken);

        public async ValueTask<Result<Unit>> Remove(string path, bool allowUnpushed, CancellationToken cancellationToken)
        {
            if (rig.BeforeGitRemove is { } hook)
            {
                await hook(path, cancellationToken).ConfigureAwait(false);
            }

            return await rig._worktrees.Remove(path, allowUnpushed, cancellationToken).ConfigureAwait(false);
        }

        public ValueTask<Result<string>> Root(string repoRoot, CancellationToken cancellationToken) => rig._worktrees.Root(repoRoot, cancellationToken);

        public ValueTask<Result<Unit>> Reuse(string path, string branch, string baseCommit, CancellationToken cancellationToken) => rig._worktrees.Reuse(path, branch, baseCommit, cancellationToken);
    }

    private sealed class NoTracking : IWorktreeTracking
    {
        public ValueTask Track(ManagedWorktree worktree, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask Release(ManagedWorktree worktree, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    private sealed class Approved(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }

    private sealed class WritesWhileChecked(IWorktreeInspector inner, string file) : IWorktreeInspector
    {
        public async ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken)
        {
            await File.WriteAllTextAsync(Path.Combine(path, file), "late", cancellationToken);
            return await inner.HeldBy(path, cancellationToken);
        }

        public ValueTask<IReadOnlyList<string>?> Ignored(string path, CancellationToken cancellationToken) => inner.Ignored(path, cancellationToken);

        public ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken) => inner.Inspect(worktree, cancellationToken);

        public ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken) => inner.Untracked(repoRoot, tracked, cancellationToken);

        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => inner.IsBranchName(repoRoot, branch, cancellationToken);

        public bool IsContained(string root, string path) => inner.IsContained(root, path);

        public bool FolderExists(string path) => inner.FolderExists(path);

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => inner.Unpushed(worktree, cancellationToken);

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => inner.StatusSummary(path, cancellationToken);

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => inner.HeadCommit(path, cancellationToken);

        public bool IsLeftover(string path) => inner.IsLeftover(path);

        public bool HasGit(string path) => inner.HasGit(path);

        public string? HalfMade(string path) => inner.HalfMade(path);

        public ValueTask<string?> CurrentBranch(string path, CancellationToken cancellationToken) => inner.CurrentBranch(path, cancellationToken);
    }
}
