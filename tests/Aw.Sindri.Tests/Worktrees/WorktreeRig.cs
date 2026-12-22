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
        _worktrees = new LaunchWorktrees(git, git, static _ => ValueTask.FromResult<WorktreeSettings?>(null), name => name == "AW_WORKTREE_ROOT" ? Path.Combine(_home.Path, "aw-wt", "demo") : null);
    }

    internal TempGitRepo Repo { get; }

    /// <summary>The profile's second repo, 'other'.</summary>
    internal TempGitRepo Other { get; }

    /// <summary>The repo's worktree root.</summary>
    internal string Root { get; }

    internal GitWorktreeInspector Inspector { get; } = new();

    /// <summary>The inspector the list reads through when a test puts one in front of <see cref="Inspector"/> (issue 5497: a git that never answers); null for the real one.</summary>
    internal IWorktreeInspector? ListInspector { get; set; }

    /// <summary>The list's time limit a tree and how many it reads at a time.</summary>
    internal WorktreeReadLimits Limits { get; set; } = WorktreeReadLimits.Default;

    /// <summary>The worktrees the manager tracks.</summary>
    internal IWorktreeRegistry Registry => _registry;

    /// <summary>The one removal 'sindri worktree remove' and 'board_settle' share, over the rig's git repos.</summary>
    internal TrackedWorktreeRemoval Removal => new(_worktrees, _registry, Inspector, Tracking);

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

    /// <summary>The time a new record gets.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>What create, remove and sweep tell about a tree (issue 5328): nothing is listening until a test puts the real one here.</summary>
    internal IWorktreeTracking Tracking { get; set; } = new NoTracking();

    /// <summary>The collector's snapshot the list reads; nothing is published until a test does.</summary>
    internal InMemorySessionSnapshot Sessions { get; } = new();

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
            var row = new ManagedWorktree(CreateWorktreeService.IdOf(path), repo, root.Path, branch, path, owner, baseCommit, strategy, DateTimeOffset.UnixEpoch.AddSeconds(i));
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
        new CreateWorktreeService(Access(caller), Launch, _registry, DecorateInspector?.Invoke(Inspector) ?? Inspector, Clock, Tracking).Handle(new CreateWorktreeRequest(branch, repo, issue, from, reuseClean), TestContext.Current.CancellationToken);

    /// <summary>Commits an empty commit on the repo's checked-out branch and answers its sha.</summary>
    internal async Task<string> CommitOnMain(string message)
    {
        _ = await Repo.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", message);
        return await Repo.Git("rev-parse", "HEAD");
    }

    internal ValueTask<Result<ListWorktreesResponse>> List(CallerContext caller, bool stale = false, string? repo = null) =>
        new ListWorktreesService(Access(caller), _registry, new WorktreeReads(ListInspector ?? Inspector, Limits, TimeProvider.System, NullLogger<WorktreeReads>.Instance), SizeSource, PullSource ?? new SetPulls(PrStates, MergedHeads), new WorktreeFolders(Sessions, new FileRepoScanTree(_home.Path)), NullLogger<ListWorktreesService>.Instance).Handle(new ListWorktreesRequest(repo, stale), TestContext.Current.CancellationToken);

    internal ValueTask<Result<RemovedManagedWorktree>> Remove(CallerContext caller, string id) =>
        new RemoveWorktreeService(Access(caller), _registry, Removal).Handle(new RemoveWorktreeRequest(id), TestContext.Current.CancellationToken);

    internal ValueTask<Result<SweepWorktreesResponse>> Sweep(CallerContext caller, bool apply = false) =>
        new SweepWorktreesService(Access(caller), Removal, _registry, Inspector, Tracking, PullSource ?? new SetPulls(PrStates, MergedHeads), NullLogger<SweepWorktreesService>.Instance).Handle(new SweepWorktreesRequest(Repo: null, apply), TestContext.Current.CancellationToken);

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
        _registry.Dispose();
        _home.Dispose();
        Repo.Dispose();
        Other.Dispose();
    }

    private WorktreeAccess Access(CallerContext caller) => new(new FixedCallerContextAccessor(caller), new Approved(new LoadedProfile(
        new SindriProfile(1, "thor", Repos: [new RepoEntry("demo", Repo.Path), new RepoEntry("other", Other.Path)]), ProfileHash.From(new string('a', 64)), "/home/profile.yaml")));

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

    private sealed class NoTracking : IWorktreeTracking
    {
        public ValueTask Track(ManagedWorktree worktree, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask Release(ManagedWorktree worktree, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    private sealed class Approved(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }
}
