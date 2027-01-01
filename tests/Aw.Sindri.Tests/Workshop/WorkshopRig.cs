using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.ApproveWorkshop;
using Aw.Sindri.Features.GetWorkshop;
using Aw.Sindri.Features.WriteWorkshopDraft;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>The workshop services over the real adapters: two git repos the profile names 'demo' and 'other', and a throwaway home.</summary>
internal sealed class WorkshopRig : IDisposable
{
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this file
    internal const string File = """
        { "version": 1, "steps": [
          { "name": "api", "kind": "server", "run": ["python3", "api.py", "{port}"], "ready": "/health", "settings": ".env" },
          { "name": "web", "kind": "server", "run": ["python3", "web.py", "{port}", "{port:api}"], "ready": "/", "open": true } ] }
        """;
#pragma warning restore MA0136

    private readonly TempHome _home = new();
    private readonly FileWorktreeRegistry _registry;
    private readonly FileWorkshopFiles _files = new();
    private readonly InMemoryProfiles _profiles = new();

    private WorkshopRig(TempGitRepo repo, TempGitRepo other)
    {
        Repo = repo;
        Other = other;
        _registry = new FileWorktreeRegistry(Path.Combine(_home.Path, "worktrees", "registry.json"));
        _profiles.Live = new LoadedProfile(new SindriProfile(1, "thor", Repos: [new RepoEntry("demo", repo.Path), new RepoEntry("other", other.Path)]), ProfileHash.From(new string('a', 64)), "/home/profile.yaml");
    }

    internal TempGitRepo Repo { get; }

    internal TempGitRepo Other { get; }

    internal string ApprovalsFile => Path.Combine(_home.Path, "workshop", "approvals.json");

    internal static async Task<WorkshopRig> Create()
    {
        var rig = new WorkshopRig(await TempGitRepo.Create(), await TempGitRepo.Create());
        Write(rig.Repo.Path, File);
        return rig;
    }

    internal static void Write(string checkout, string text)
    {
        _ = Directory.CreateDirectory(Path.Combine(checkout, ".agentic-workflow"));
        System.IO.File.WriteAllText(Path.Combine(checkout, WorkshopPlan.RelativePath), text);
    }

    /// <summary>Points the profile's 'demo' at another folder.</summary>
    internal void Move(string folder) =>
        _profiles.Live = new LoadedProfile(new SindriProfile(1, "thor", Repos: [new RepoEntry("demo", folder)]), ProfileHash.From(new string('b', 64)), "/home/profile.yaml");

    internal static CallerContext Human() => new CallerContextBuilder().Human().InRepo("demo").Build();

    /// <summary>Adds a git worktree of 'demo' beside it, with the same workshop file.</summary>
    internal async Task<string> Worktree(string name)
    {
        var path = Path.Combine(Path.GetDirectoryName(Repo.Path) ?? Repo.Path, name);
        _ = await Repo.Git("worktree", "add", "-q", "-b", name, path);
        Write(path, File);
        return path;
    }

    internal async Task<Result<GetWorkshopResponse>> Get(CallerContext? caller = null, string? repo = null, string? worktree = null)
    {
        using var approvals = new FileWorkshopApprovals(_home.Path);
        return await new GetWorkshopService(Worktrees(caller ?? Human()), _files, approvals).Handle(new GetWorkshopRequest(repo, worktree), TestContext.Current.CancellationToken);
    }

    /// <summary>Approves with a store of its own, so each call is what a new start of Sindri would do.</summary>
    internal async Task<Result<WorkshopApproval>> Approve(string hash, CallerContext? caller = null, string? repo = null, string? worktree = null)
    {
        var who = caller ?? Human();
        using var approvals = new FileWorkshopApprovals(_home.Path);
        return await new ApproveWorkshopService(new FixedCallerContextAccessor(who), Worktrees(who), _files, approvals, new FakeTimeProvider(KnownInstants.Epoch))
            .Handle(new ApproveWorkshopRequest(hash, repo, worktree), TestContext.Current.CancellationToken);
    }

    internal async Task<Result<WriteWorkshopDraftResponse>> WriteDraft(string hash, CallerContext caller)
    {
        var worktrees = Worktrees(caller);
        return await new WriteWorkshopDraftService(new FixedCallerContextAccessor(caller), worktrees, new FileWorkshopDrafts(), _files)
            .Handle(new WriteWorkshopDraftRequest(hash), TestContext.Current.CancellationToken);
    }

    /// <summary>Starts a checkout's app, so the approval decides.</summary>
    internal async Task<Result<WorkshopRun>> Start(IWorkshopRunner runner, string worktree)
    {
        using var approvals = new FileWorkshopApprovals(_home.Path);
        var target = await Worktrees(Human()).Find(repo: null, worktree, TestContext.Current.CancellationToken);
        return await new WorkshopStarts(_files, approvals, runner).Start(target.Value, TestContext.Current.CancellationToken);
    }

    public void Dispose()
    {
        _registry.Dispose();
        _home.Dispose();
        Repo.Dispose();
        Other.Dispose();
    }

    private WorkshopWorktrees Worktrees(CallerContext caller) => new(new WorktreeAccess(new FixedCallerContextAccessor(caller), _profiles), new GitWorktreeInspector(), _registry, _files);
}
