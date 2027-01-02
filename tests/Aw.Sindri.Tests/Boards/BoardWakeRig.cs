using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The live waker over the real card gate, the in-memory ledger, views and run rows, with a stand-in for the card's agent. A test records the cards, runs and agents it is about.</summary>
internal sealed class BoardWakeRig : IDisposable
{
    internal const string Pr = "acme/api#42";
    internal const string Sha = "abc1234def";
    internal const string OtherSha = "fed4321cba";

    private static readonly WorkflowId _events = WorkflowId.From("WF-00000000000000000000000000000002");
    private static readonly WorkflowSlug _eventSlug = WorkflowSlug.From("event-pr-ci-failed");
    private static readonly WorkflowId _stages = WorkflowId.From("WF-00000000000000000000000000000003");
    private static readonly WorkflowSlug _stageSlug = WorkflowSlug.From("stage-in-review");
    private static readonly WorkflowId _conflicts = WorkflowId.From("WF-00000000000000000000000000000004");
    private static readonly WorkflowSlug _conflictSlug = WorkflowSlug.From("event-pr-conflict");
    private static readonly WorkflowId _comments = WorkflowId.From("WF-00000000000000000000000000000005");
    private static readonly WorkflowSlug _commentSlug = WorkflowSlug.From("event-pr-review-comment");
    private static readonly NodeId _wake = NodeId.From("wake");

    private BoardBaseChecks? _base;
    private int _runs;

    private BoardWakeRig(CardGateRig cards)
    {
        Cards = cards;
    }

    internal CardGateRig Cards { get; }

    internal FakeLiveAgent Live { get; } = new();

    internal NoWakes Wakes { get; } = new();

    /// <summary>The forge; it doesn't know the pull request until <see cref="OnForge"/>.</summary>
    internal FakePullRequests Forge { get; } = new(["github.com"]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<BoardWakeRig> Start()
    {
        var rig = new BoardWakeRig(await CardGateRig.Start());
        await rig.Workflow(_events, _eventSlug, Node("checks", "connection_event"), Node("wake", BoardCardWakeBlock.TypeName), Skill("fix", "pr-champion"));
        await rig.Workflow(_conflicts, _conflictSlug, Node("conflict", "connection_event"), Node("wake", BoardCardWakeBlock.TypeName), Skill("fix", "pr-champion"));
        await rig.Workflow(_comments, _commentSlug, Node("comment", "connection_event"), Node("wake", BoardCardWakeBlock.TypeName));
        await rig.Workflow(_stages, _stageSlug, Skill("build", "spec-to-proven-pr"), Skill("review", "review"), Skill("diagnose", "root-cause"), Skill("champion", "pr-champion"), Node("wait_ci", PrWaitBlock.TypeName));
        return rig;
    }

    /// <summary>A new process: what it read of the base branches is gone, the ledger is not.</summary>
    internal void Restart() => _base = null;

    internal BoardCardWaker Waker()
    {
        var slice = Cards.H.Boards.Slice;
        var views = Cards.H.Boards.Views.Views;
        var store = new BoardBindings(views, slice.Store, slice.Held, slice.Events, new BoardCardsHarness.Folding(Cards.H, lag: 0), Cards.Workflows, slice.Clock);
        _base ??= new BoardBaseChecks(Forge, slice.Clock);
        return new BoardCardWaker(
            Cards.Gate,
            Forge,
            new BoardSettleLookup(views, slice.Store, Cards.H.Progress()),
            new BoardWakeRuns(Cards.Runs, Cards.Workflows),
            new BoardWakeMessenger(Cards.H.Cards(), Live, slice.Callers, new CardOwnAgents(views, slice.Store), new CardAgentProof(slice.Clock), Wakes, new NoHistory()),
            new BoardMainRed(_base, store, Cards.Runs, slice.Clock));
    }

    /// <summary>One event run of the workflow and what its wake node decides.</summary>
    internal async Task<Result<BoardWoken>> Red(string sha = Sha) => await Wake(await EventRun(sha), sha);

    internal ValueTask<Result<BoardWoken>> Wake(WorkflowRunId run, string sha = Sha) => Waker().Wake(new BoardWakeAsk(run, _wake, Pr, sha), Token);

    /// <summary>One run of the workflow for a conflict, ended by what its node decided, as the block writes it.</summary>
    internal async Task<BoardWoken> Conflict()
    {
        var run = await EventRun();
        var woken = (await Waker().Wake(new BoardWakeAsk(run, _wake, Pr, Sha) { Conflict = true }, Token)).Value;
        var output = new JsonObject { [BoardCardWakeBlock.OutcomeField] = BoardCardWakeBlock.Name(woken.Branch), ["eventKey"] = woken.EventKey }.ToJsonString();
        _ = (await Cards.Runs.RecordNodeRun(new NodeRun(run, _wake, 0, NodeRunStatus.Succeeded, Input: null, output, Truncated: false, Error: null, Usage: null), Token)).Value;
        _ = (await Cards.Runs.SetStatus(run, WorkflowRunStatus.Succeeded, outputs: null, error: null, Token)).Value;
        return woken;
    }

    /// <summary>A running run a conflict event of the pull request started.</summary>
    internal Task<WorkflowRunId> ConflictRun() =>
        Run(_conflicts, _conflictSlug, new JsonObject { ["repo"] = "acme/api", ["number"] = 42, ["headSha"] = Sha, ["kind"] = "connection_event", ["event"] = "github.pr.conflict" });

    internal ValueTask<Result<BoardWoken>> WakeConflict(WorkflowRunId run) => Waker().Wake(new BoardWakeAsk(run, _wake, Pr, Sha) { Conflict = true }, Token);

    /// <summary>What the wake node of a proof run of the card decides.</summary>
    internal ValueTask<Result<BoardWoken>> ProofFailed(WorkflowRunId run) => Waker().Wake(new BoardWakeAsk(run, _wake, Pr, Sha) { ProofFailed = true }, Token);

    /// <summary>A running run a comment on the pull request started.</summary>
    internal Task<WorkflowRunId> CommentRun(string body = "please rename this") =>
        Run(_comments, _commentSlug, new JsonObject { ["repo"] = "acme/api", ["number"] = 42, ["body"] = body, ["kind"] = "connection_event", ["event"] = "github.pr.comment" });

    /// <summary>A run of a comment workflow that also has a step of <paramref name="type"/>, as the one installed before the ops file has.</summary>
    internal async Task<WorkflowRunId> CommentRunWithStep(string type)
    {
        var id = WorkflowId.From("WF-00000000000000000000000000000006");
        var slug = WorkflowSlug.From("comment-with-agent");
        await Workflow(id, slug, Node("comment", "connection_event"), Node("wake", BoardCardWakeBlock.TypeName), Node("address", type));
        return await Run(id, slug, new JsonObject { ["repo"] = "acme/api", ["number"] = 42, ["kind"] = "connection_event", ["event"] = "github.pr.comment" });
    }

    /// <summary>What the wake node of a comment run decides; the comment's own run when none is given.</summary>
    internal async ValueTask<Result<BoardWoken>> Comment(WorkflowRunId? run = null, string delivery = "d1")
    {
        var asking = run ?? await CommentRun();
        return await Waker().Wake(new BoardWakeAsk(asking, _wake, Pr, string.Empty) { Comment = true, CommentKey = "comment:" + delivery, Commenter = "jthorare" }, Token);
    }

    /// <summary>The pull request is open, red and does not merge.</summary>
    internal void RedAndConflicting()
    {
        var pull = OnForge();
        pull.ChecksState = PullChecksState.Failing;
        pull.Mergeable = false;
        Forge.BranchChecks[pull.Base] = [new BranchCommitChecks(pull.BaseSha ?? "ba5e000", [])];
    }

    internal void Later() => Cards.H.Boards.Slice.Clock.Advance(TimeSpan.FromMinutes(1));

    /// <summary>Moves the card to its board's last column.</summary>
    internal async Task Finish(BoardCardId card)
    {
        var row = await Cards.Row(card);
        var board = (await Cards.H.Boards.Views.Views.Get<BoardRow>(ViewNames.Boards, row.Board.Value, Token)).Value!;
        _ = (await Cards.H.Cards().Move(new BoardCardMoving(card, board.Columns[^1]), Token)).Value;
    }

    /// <summary>A card on the Work board, bound to the pull request.</summary>
    internal async Task<BoardCardId> Card()
    {
        var card = await Cards.Card("a");
        var row = await Cards.Row(card);
        await Cards.H.Record(EventTypes.BoardCardPrBound, new BoardCardPrBound(card, Pr, row.Version + 1), "test.pr-bound:" + card.Value);
        return card;
    }

    /// <summary>What the forge says about the pull request now.</summary>
    internal FakePull OnForge(string sha = Sha) => Forge.Add(new PullRepo("github.com", "acme", "api"), 42, "topic", sha);

    /// <summary>Ends a stage run.</summary>
    internal async Task EndStage(WorkflowRunId run) => _ = (await Cards.Runs.SetStatus(run, WorkflowRunStatus.Succeeded, outputs: null, error: null, Token)).Value;

    internal async Task HandsOff(BoardCardId card) => _ = (await Cards.H.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;

    /// <summary>A running run a red event of the pull request started.</summary>
    internal Task<WorkflowRunId> EventRun(string sha = Sha) =>
        Run(_events, _eventSlug, new JsonObject { ["repo"] = "acme/api", ["number"] = 42, ["headSha"] = sha, ["kind"] = "connection_event", ["event"] = "github.pr.checks" });

    /// <summary>Ends an event run whose wake node left by <paramref name="branch"/>.</summary>
    internal async Task End(WorkflowRunId run, BoardWakeBranch branch)
    {
        await Left(run, branch);
        _ = (await Cards.Runs.SetStatus(run, WorkflowRunStatus.Succeeded, outputs: null, error: null, Token)).Value;
    }

    /// <summary>The wake node left by <paramref name="branch"/> and the run goes on.</summary>
    internal async Task Left(WorkflowRunId run, BoardWakeBranch branch)
    {
        var output = new JsonObject { [BoardCardWakeBlock.OutcomeField] = BoardCardWakeBlock.Name(branch) }.ToJsonString();
        _ = (await Cards.Runs.RecordNodeRun(new NodeRun(run, _wake, 0, NodeRunStatus.Succeeded, Input: null, output, Truncated: false, Error: null, Usage: null), Token)).Value;
    }

    /// <summary>A running stage run of the card, at one of its steps: 'build', 'review', 'diagnose', 'champion' or 'wait_ci'.</summary>
    internal async Task<WorkflowRunId> StageRun(BoardCardId card, string step)
    {
        var trigger = new JsonObject { ["kind"] = "board_binding", ["payload"] = new JsonObject { ["cardId"] = card.Value } };
        var run = await Run(_stages, _stageSlug, trigger);
        _ = (await Cards.Runs.RecordNodeRun(new NodeRun(run, NodeId.From(step), 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;
        await Cards.H.Record(EventTypes.WorkflowRunStarted, new WorkflowRunStartedPayload(run, _stages, 1, trigger.ToJsonString(), "service:boards", WorkflowRunMode.Live), "workflow.run.started:" + run.Value);
        return run;
    }

    /// <summary>A live agent of a run's step.</summary>
    internal Task Agent(WorkflowRunId run, string step)
    {
        Live.HasAgent = true;
        return Launched(run.Value, step);
    }

    /// <summary>A live agent linked to the card, with no run.</summary>
    internal async Task LinkedAgent(BoardCardId card)
    {
        Live.HasAgent = true;
        await Launched(run: null, step: null);
        _ = (await Cards.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(A.FirstLaunchId)), Token)).Value;
    }

    public void Dispose() => Cards.Gate.Dispose();

    private Task Launched(string? run, string? step) => Launched(run, step, A.FirstLaunchId);

    private Task Launched(string? run, string? step, LaunchId launch)
    {
        var started = new LaunchStarted(
            launch, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), SessionId: null, "sindri ITM-1",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux", "attach"], CatalogSource.Builtin, "hash")
        { Run = run, Node = step };
        return Cards.H.Record(EventTypes.LaunchStarted, started, "launch.outcome:" + launch.Value);
    }

    private async Task<WorkflowRunId> Run(WorkflowId workflow, WorkflowSlug slug, JsonObject trigger)
    {
        var id = WorkflowRunId.Of(slug, 1, ++_runs);
        var run = new WorkflowRun(id, workflow, 1, trigger.ToJsonString(), WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, Cards.H.Boards.Slice.Clock.GetUtcNow(), EndedAt: null);
        return (await Cards.Runs.Insert(run, Token)).Value.Id;
    }

    private async Task Workflow(WorkflowId id, WorkflowSlug slug, params GraphNode[] nodes)
    {
        var spec = new GraphSpec(Version: 1, Name: slug.Value, Description: null, Concurrency: "unlimited", Resources: null, Nodes: nodes, Edges: []);
        _ = (await Cards.Workflows.Create(id, slug, spec, "owner", Token)).Value;
    }

    private static GraphNode Node(string id, string type) => new(NodeId.From(id), type, Title: null, []);

    private static GraphNode Skill(string id, string skill) => new(NodeId.From(id), "run_skill", Title: null, new JsonObject { ["skill"] = skill });

    /// <summary>Stands in for the card's agent: it keeps what it is told. With none it answers as the live one does for a card that never had one.</summary>
    internal sealed class FakeLiveAgent : ICardLiveAgent
    {
        internal List<NewCardWake> Messages { get; } = [];

        /// <summary>Whether the card has an agent.</summary>
        internal bool HasAgent { get; set; }

        /// <summary>What the agent answers instead of taking the message.</summary>
        internal Error? Refusal { get; set; }

        public ValueTask<Result<CardAgentTold>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
        {
            if (Refusal is { } refusal)
            {
                return ValueTask.FromResult<Result<CardAgentTold>>(refusal);
            }

            if (!HasAgent)
            {
                return ValueTask.FromResult<Result<CardAgentTold>>(SindriErrors.WakeNotBuilt.With("no agent of this card"));
            }

            Messages.Add(message);
            var wake = new CardWake(message.Card, message.Request, message.Hash, message.Payload, CardWakeState.Waiting);
            return ValueTask.FromResult<Result<CardAgentTold>>(new CardAgentTold(wake, A.FirstLaunchId.Value, Run: null, Node: null, Note: null));
        }

        public ValueTask<Result<CardAgentTold>> Told(CardWake wake, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<long>> Number(BoardCardDetail card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Has(BoardCardDetail card, LaunchId launch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Unstarted(CardWake wake, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Carried(CardWake wake, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
