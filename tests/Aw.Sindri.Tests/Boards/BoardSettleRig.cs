using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Features.SweepWorktrees;
using Aw.Sindri.Infrastructure.Setup;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Worktrees;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The live settler over the real card gate and card writer (an in-memory ledger and views) and the real worktree manager over a throwaway git repo. A card, its PR, its worktree, the activation and the run are
/// each recorded by a call, so a test leaves out exactly the fact it is about.
/// </summary>
internal sealed class BoardSettleRig : IDisposable
{
    internal const string Pr = "acme/api#42";
    internal const string OtherPr = "acme/api#43";

    private int _runs;

    private BoardSettleRig(CardGateRig cards, WorktreeRig trees)
    {
        Cards = cards;
        Trees = trees;
        Sessions = Seen();
    }

    internal CardGateRig Cards { get; }

    internal WorktreeRig Trees { get; }

    /// <summary>The stored PR records.</summary>
    internal PullRecords Pulls { get; } = new();

    /// <summary>The repo the checkout's origin names.</summary>
    internal static PullRepo Api { get; } = new("github.com", "acme", "api");

    /// <summary>The forge, with no open pull request until a test adds one.</summary>
    internal FakePullRequests Forge { get; } = new(["github.com"]);

    /// <summary>The agents Sindri started.</summary>
    internal OpenedLaunches Launches { get; } = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The live sessions: the collector looked just now and found none, unless a test sets it.</summary>
    internal InMemorySessionSnapshot Sessions { get; set; }

    /// <summary>How far the views are for the card writer; null for a wait that folds the ledger into them.</summary>
    internal IProjectorStatus? WriterProgress { get; set; }

    /// <summary>A collector's look, <paramref name="age"/> ago, that found one session working in <paramref name="cwd"/>, or none, and couldn't read the source <paramref name="unread"/>. With <paramref name="folderUnread"/> it found the session and no folder for it.</summary>
    internal InMemorySessionSnapshot Seen(string? cwd = null, TimeSpan age = default, string? unread = null, bool folderUnread = false)
    {
        var sessions = new InMemorySessionSnapshot();
        ObservedSession[] seen = cwd is null && !folderUnread
            ? []
            : [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("s-1")), 1, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch) { Cwd = cwd }];
        SessionProblem[] problems = unread is null ? [] : [SessionProblems.Source(unread)];
        sessions.Publish(new SessionSnapshot(seen, [], problems, Cards.H.Boards.Slice.Clock.GetUtcNow() - age));
        return sessions;
    }

    internal static async Task<BoardSettleRig> Start()
    {
        var rig = new BoardSettleRig(await CardGateRig.Start(), await WorktreeRig.Create());
        _ = await rig.Trees.Repo.Git("remote", "add", "origin", "https://github.com/acme/api.git");
        rig.Cards.H.Boards.Profile(new RepoEntry("demo", rig.Trees.Repo.Path));
        return rig;
    }

    /// <summary>The cleanup of ended runs' worktrees, with the inspector a test puts in front of the real one.</summary>
    internal EndedRunTrees EndedRunTrees(Func<IWorktreeInspector, IWorktreeInspector> inspect, EndedRunKept kept)
    {
        var slice = Cards.H.Boards.Slice;
        var views = Cards.H.Boards.Views.Views;
        var folders = new FileRepoScanTree(Trees.Repo.Path);
        var repos = new BoardRepos(slice.Profiles, folders, slice.Clock, new DefaultBoardsSeen());
        var inspector = inspect(Trees.Inspector);
        var runTrees = new CardRunWorktrees(views, repos, inspector, Trees.Launch, folders);
        var checks = new EndedRunChecks(views, inspector, new WorktreeAgents(Sessions, folders, slice.Clock), new OpenedTreeChecks(Launches, slice.Clock), slice.Clock);
        var reads = new LocalTreeReads(views, Pulls, new BranchPulls(repos, new FakeForgeRepos().Put(Trees.Repo.Path, Api), Forge, slice.Clock), Trees.Launch);
        return new EndedRunTrees(new EndedRunList(views, repos, runTrees, Trees.Registry, folders, inspector), reads, checks, Trees.Removal, new SdkBuildOutput(), kept);
    }

    /// <summary>'sindri worktree sweep' of a person.</summary>
    internal async Task<SweepWorktreesResponse> SweepCommand(bool apply)
    {
        Trees.Local = EndedRunTrees(static inner => inner, new EndedRunKept());
        return (await Trees.Sweep(WorktreeRig.Human(), apply)).Value;
    }

    /// <summary>The settler of one process.</summary>
    internal BoardSettler Settler()
    {
        var slice = Cards.H.Boards.Slice;
        var views = Cards.H.Boards.Views.Views;
        var folders = new FileRepoScanTree(Trees.Repo.Path);
        var repos = new BoardRepos(slice.Profiles, folders, slice.Clock, new DefaultBoardsSeen());
        var runTrees = new CardRunWorktrees(views, repos, Trees.Inspector, Trees.Launch, folders);
        return new BoardSettler(
            Cards.Gate,
            new BoardSettleAuthority(Cards.Runs, Cards.Workflows, slice.Store, slice.Events),
            Pulls,
            new BoardSettleLookup(views, slice.Store, Cards.H.Progress()),
            new BoardSettleWorktrees(views, Trees.Registry, Trees.Removal, runTrees, Trees.Inspector, new WorktreeAgents(Sessions, folders, slice.Clock)),
            WriterProgress is { } progress ? new BoardCards(views, slice.Store, slice.Held, slice.Events, progress, new PassThroughScrubber(), Cards.Gate) : Cards.H.Cards(),
            slice.Held);
    }

    internal ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card) => Settler().Settle(run, card, Token);

    /// <summary>A card in the first column of the Work board, bound to a PR.</summary>
    internal async Task<BoardCardId> Card(string key = "a", string pr = Pr)
    {
        var card = await Cards.Card(key);
        var row = await Cards.Row(card);
        await Cards.H.Record(EventTypes.BoardCardPrBound, new BoardCardPrBound(card, pr, row.Version + 1), "test.pr-bound:" + card.Value);
        await Cards.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(row.Board, AutoMove: true), "test.auto-move:" + card.Value);
        return card;
    }

    internal async Task AutoMoveOff(BoardCardId card)
    {
        var row = await Cards.Row(card);
        await Cards.H.Record(EventTypes.BoardSettingsUpdated, new BoardSettingsUpdated(row.Board, AutoMove: false), "test.auto-move-off:" + card.Value);
    }

    /// <summary>A real worktree on a new branch, tracked for a PR or a card.</summary>
    internal async Task<WorktreeView> Tree(string branch = "feat/settle", string? pr = Pr, BoardCardId? card = null)
    {
        var made = (await Trees.Create(WorktreeRig.Human(), branch)).Value;
        // why: the manager gives every tree it makes an id
        var id = made.WorktreeId!.Value;
        await Cards.H.Record(EventTypes.WorktreeTracked, new WorktreeTracked(id, "acme/api", made.Path, branch, Session: null, card, pr), "test.tracked:" + id.Value);
        return made;
    }

    /// <summary>
    /// The worktree a workflow run made for one node, as a launch leaves it (issue 5849): under the checkout's '.claude/worktrees', on the node's branch at main, and in no registry. The run is recorded and folded into the views.
    /// </summary>
    internal async Task<(string Path, string Branch)> RunTree(string trigger, string node = "build", bool ended = true, WorkflowRunId? madeBy = null, string status = "succeeded")
    {
        var run = madeBy ?? CardGateRig.Run(++_runs);
        await Cards.H.Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, CardGateRig.Workflow, 1, trigger, "human:cli", WorkflowRunMode.Live), "test.run-started:" + run.Value);
        if (ended)
        {
            await Cards.H.Record(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, status, Error: null, "human:cli", WorkflowRunMode.Live), "test.run-finished:" + run.Value);
        }

        await Cards.H.Boards.CatchUp();
        var address = NodeRunAddress.Of(run, NodeId.From(node));
        var path = RunAgentLaunches.WorktreeFor(address, Trees.Repo.Path);
        _ = await Trees.Repo.Git("worktree", "add", "-q", "-b", address.WorkBranch, path, "main");
        return (path, address.WorkBranch);
    }

    /// <summary>Ignores <paramref name="rules"/> in every tree of the repo, as a '.gitignore' on main would.</summary>
    internal async Task Ignore(params string[] rules)
    {
        var info = Path.Combine(Trees.Repo.Path, ".git", "info");
        _ = Directory.CreateDirectory(info);
        await File.AppendAllLinesAsync(Path.Combine(info, "exclude"), rules, Token);
    }

    /// <summary>Writes a file into a tree.</summary>
    internal static async Task Write(string tree, string file)
    {
        var path = Path.Combine(tree, file);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);   // why: a path in a tree has a folder
        await File.WriteAllTextAsync(path, "work", Token);
    }

    /// <summary>Turns a revision of the workflow on, as the activate slice does: the store first, then the event with who asked.</summary>
    internal async Task Activate(string by = "human:cli", int revision = 1)
    {
        _ = (await Cards.Workflows.Activate(CardGateRig.Workflow, revision, Token)).Value;
        await Cards.H.Record(EventTypes.WorkflowActivated, new WorkflowChangedPayload(CardGateRig.Workflow, CardGateRig.Slug, revision, SpecHash: null, by), string.Create(CultureInfo.InvariantCulture, $"test.activated:{by}:{revision}"));
    }

    /// <summary>A running run of revision 1.</summary>
    internal async Task<WorkflowRunId> Run(string trigger, string mode = WorkflowRunMode.Live)
    {
        var run = new WorkflowRun(CardGateRig.Run(++_runs), CardGateRig.Workflow, 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, Cards.H.Boards.Slice.Clock.GetUtcNow(), EndedAt: null, mode);
        return (await Cards.Runs.Insert(run, Token)).Value.Id;
    }

    /// <summary>The trigger a poll writes for a PR event.</summary>
    internal static string PullEvent(string pr = Pr, string kind = "github.pr.merged", string? headSha = null)
    {
        Assert.True(BoardPr.TryParse(pr, out var repo, out var number));
        return new JsonObject { ["repo"] = repo, ["number"] = number, ["headSha"] = headSha, ["kind"] = "connection_event", ["connection"] = "github:work", ["event"] = kind, ["deliveryId"] = "d-1" }.ToJsonString();
    }

    /// <summary>The trigger a hand start records.</summary>
    internal static string ManualStart(BoardCardId card, string by = "human:cli") =>
        new JsonObject { ["kind"] = "manual", ["payload"] = new JsonObject { ["cardId"] = card.Value }, ["by"] = by }.ToJsonString();

    /// <summary>The trigger a re-run records: the first trigger's fields, then its own.</summary>
    internal static string Rerun(string first, string by)
    {
        // why: the first trigger comes from one of the two builders above
        var trigger = JsonNode.Parse(first)!.AsObject();
        var original = trigger.DeepClone();
        trigger["kind"] = WorkflowRunNumbers.Rerun;
        trigger["by"] = by;
        trigger["original"] = original;
        return trigger.ToJsonString();
    }

    internal async Task<string> Column(BoardCardId card) => (await Cards.Row(card)).Column;

    internal int Moves => Cards.H.Count(EventTypes.BoardCardMoved);

    public void Dispose()
    {
        Cards.Gate.Dispose();
        Trees.Dispose();
    }

    /// <summary>The stored PR records a test sets, backed by <see cref="FakeOpenPrIndex"/>.</summary>
    internal sealed class PullRecords : IOpenPrIndex
    {
        private readonly FakeOpenPrIndex _inner = new();
        private readonly Dictionary<string, ClosedPull> _closed = new(StringComparer.Ordinal) { [Pr] = new ClosedPull(Merged: true) };

        /// <summary>Whether the GitHub source can be trusted to say a PR closed.</summary>
        public bool Trusted { get; set; } = true;

        /// <summary>Runs while the settler reads the records, so inside the card's lock.</summary>
        public Action? Reading { get; set; }

        /// <summary>Sets a PR's record: merged (with optional merged head commit sha), closed without a merge, or (null) no closed record.</summary>
        public void Set(string pr, bool? merged, string? headSha = null)
        {
            _ = _closed.Remove(pr);
            if (merged is { } value)
            {
                _closed[pr] = new ClosedPull(value, value ? headSha : null);
            }
        }

        public ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken)
        {
            Reading?.Invoke();
            _ = Trusted
                ? _inner.AnswerPulls([.. _closed.Select(static p => (p.Key, p.Value))])
                : _inner.Untrusted();
            return _inner.Closed(prs, cancellationToken);
        }
    }
}
