using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Boards;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The golden of 'GET /sindri/worktrees' (D13, issue 5042): the cap, a tracked tree with a size, a PR state and a session, a dirty tracked tree with none of the three, and a tree nobody
/// tracks. The trees are records only: the disk and git reads, the sizes, the live sessions, the stored PR record and the checkout's origin are fixed, so no folder is walked and no git runs.
/// </summary>
internal static class WorktreeScenarios
{
    private const string Repo = "demo";
    private const string Checkout = "/work/demo";
    private const string Full = "/work/aw-wt/demo/feat-login";
    private const string Quiet = "/work/aw-wt/demo/fix-flaky-sync";
    private const string Untracked = Checkout + "/.claude/worktrees/left-behind";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [("worktrees", "listed")];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Starts the host: the two-repo profile, with every source of the list but the registry file and the PR matching fixed.</summary>
    /// <param name="ct">Cancels the start.</param>
    /// <returns>The host.</returns>
    public static Task<GoldenHost> Start(CancellationToken ct) =>
        GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: static services =>
        {
            _ = services.Replace(ServiceDescriptor.Singleton<IWorktreeInspector>(new FixedInspector()));
            _ = services.Replace(ServiceDescriptor.Singleton<IWorktreeSizes>(new FixedSizes()));
            _ = services.Replace(ServiceDescriptor.Singleton<ISessionSnapshot>(new FixedSessions()));
            _ = services.Replace(ServiceDescriptor.Singleton<IReviewFacts>(Pulls()));
            _ = services.Replace(ServiceDescriptor.Singleton<IRepoScanTree>(new FakeRepoScanTree("/work").Checkout(Checkout, "https://github.com/" + BoardPulls.Repo + ".git")));
        });

    /// <summary>Tracks the two trees and returns the list's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>The body.</returns>
    public static async Task<string> Body(GoldenHost host, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(host);
        var registry = host.App.Services.GetRequiredService<IWorktreeRegistry>();
        _ = (await registry.Add(Tracked("wt_00000000000a", "feat/login", Full), ct)).Value;
        _ = (await registry.Add(Tracked("wt_00000000000b", "fix/flaky-sync", Quiet), ct)).Value;
        await ViewScenarios.CatchUp(host, ct);   // why: the PR state reads the bound PRs from the views, so they must be open first
        return (await host.Http.Ask(Get("/sindri/worktrees", Human(host.Token.Value)))).Body;
    }

    private static ManagedWorktree Tracked(string id, string branch, string path) =>
        new(id, Repo, Checkout, branch, path, "human:cli", new string('a', 40), "git_worktree", KnownInstants.Epoch);

    private static FakeReviewFacts Pulls() => new FakeReviewFacts().With(new ReviewFactsSnapshot(
        [BoardPulls.Open(7) with { HeadRef = "feat/login" }],
        new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null),
        new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

    /// <summary>The disk and git reads of the list; the calls only a create, remove or sweep makes throw.</summary>
    private sealed class FixedInspector : IWorktreeInspector
    {
        public ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new WorktreeState(Exists: true, Dirty: string.Equals(worktree.Path, Quiet, StringComparison.Ordinal), Merged: false));

        public ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyList<UntrackedWorktree>>([new UntrackedWorktree(WorktreeScenarios.Untracked, "by-hand")]);

        public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public bool IsContained(string root, string path) => throw new NotSupportedException();

        public bool FolderExists(string path) => throw new NotSupportedException();

        public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);
    }

    private sealed class FixedSizes : IWorktreeSizes
    {
        public long? Read(string path) => string.Equals(path, Full, StringComparison.Ordinal) ? 4_294_967_296L : null;

        // why: the host's loop calls this again and again, so it waits for the stop as the real cache does with nothing queued
        public async ValueTask MeasureNext(CancellationToken cancellationToken) => await Task.Delay(Timeout.Infinite, cancellationToken);
    }

    /// <summary>One session in a folder of the first tree. It ignores a publish: the collector's own first pass would otherwise replace it with what runs on the box.</summary>
    private sealed class FixedSessions : ISessionSnapshot
    {
        public SessionSnapshot? Current { get; } = new(
            [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("s-1")), 1, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch) { Cwd = Full + "/src" }], [], [], KnownInstants.Epoch);

        public void Publish(SessionSnapshot snapshot)
        {
        }
    }
}
