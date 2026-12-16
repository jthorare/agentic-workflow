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
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The worktree manager over the real adapters: a throwaway git repo named 'demo', a worktree root outside it, a registry file in a throwaway home. The caller is set per service.</summary>
internal sealed class WorktreeRig : IDisposable
{
    internal const string Launch1 = "LCH-00000000000000000000000000000001";
    internal const string Launch2 = "LCH-00000000000000000000000000000002";

    private readonly TempHome _home = new();
    private readonly FileWorktreeRegistry _registry;
    private readonly LaunchWorktrees _worktrees;

    private WorktreeRig(TempGitRepo repo)
    {
        Repo = repo;
        Root = Path.Combine(_home.Path, "aw-wt", "demo");
        _registry = new FileWorktreeRegistry(Path.Combine(_home.Path, "worktrees", "registry.json"));
        var git = new GitWorktrees();
        _worktrees = new LaunchWorktrees(git, git, static _ => ValueTask.FromResult<WorktreeSettings?>(null), name => name == "AW_WORKTREE_ROOT" ? Path.Combine(_home.Path, "aw-wt", "demo") : null);
    }

    internal TempGitRepo Repo { get; }

    /// <summary>The repo's worktree root.</summary>
    internal string Root { get; }

    internal GitWorktreeInspector Inspector { get; } = new();

    internal static async Task<WorktreeRig> Create() => new(await TempGitRepo.Create());

    internal static CallerContext Human() => new CallerContextBuilder().Human().InRepo("demo").Build();

    internal static CallerContext Session(string launch = Launch1, string repo = "demo") => new CallerContextBuilder().Launched(launch).InRepo(repo).Build();

    internal ValueTask<Result<WorktreeView>> Create(CallerContext caller, string branch, string? issue = null) =>
        new CreateWorktreeService(Access(caller), _worktrees, _registry, Inspector, TimeProvider.System).Handle(new CreateWorktreeRequest(branch, Repo: null, issue), TestContext.Current.CancellationToken);

    internal ValueTask<Result<ListWorktreesResponse>> List(CallerContext caller, bool stale = false) =>
        new ListWorktreesService(Access(caller), _registry, Inspector).Handle(new ListWorktreesRequest(Repo: null, stale), TestContext.Current.CancellationToken);

    internal ValueTask<Result<RemovedManagedWorktree>> Remove(CallerContext caller, string id) =>
        new RemoveWorktreeService(Access(caller), _worktrees, _registry, Inspector).Handle(new RemoveWorktreeRequest(id), TestContext.Current.CancellationToken);

    internal ValueTask<Result<SweepWorktreesResponse>> Sweep(CallerContext caller, bool apply = false) =>
        new SweepWorktreesService(Access(caller), _worktrees, _registry, Inspector).Handle(new SweepWorktreesRequest(Repo: null, apply), TestContext.Current.CancellationToken);

    /// <summary>Commits an empty commit in a worktree.</summary>
    internal static Task Commit(string worktree) =>
        TempGitRepo.GitIn(worktree, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "work in " + Path.GetFileName(worktree));   // why: an empty commit with the same parent, message and second has the same sha, so two branches would share a tip

    public void Dispose()
    {
        _registry.Dispose();
        _home.Dispose();
        Repo.Dispose();
    }

    private WorktreeAccess Access(CallerContext caller) => new(new FixedCallerContextAccessor(caller), new Approved(new LoadedProfile(
        new SindriProfile(1, "thor", Repos: [new RepoEntry("demo", Repo.Path)]), ProfileHash.From(new string('a', 64)), "/home/profile.yaml")));

    private sealed class Approved(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }
}
