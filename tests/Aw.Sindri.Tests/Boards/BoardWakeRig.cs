using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The live waker over the real card gate, the in-memory ledger, views and run rows, with a stand-in for the send. A test records the cards, runs and agents it is about.</summary>
internal sealed class BoardWakeRig : IDisposable
{
    internal const string Pr = "acme/api#42";
    internal const string Sha = "abc1234def";
    internal const string OtherSha = "fed4321cba";

    private static readonly WorkflowId _events = WorkflowId.From("WF-00000000000000000000000000000002");
    private static readonly WorkflowSlug _eventSlug = WorkflowSlug.From("event-pr-ci-failed");
    private static readonly WorkflowId _stages = WorkflowId.From("WF-00000000000000000000000000000003");
    private static readonly WorkflowSlug _stageSlug = WorkflowSlug.From("stage-in-review");
    private static readonly NodeId _wake = NodeId.From("wake");

    private int _runs;

    private BoardWakeRig(CardGateRig cards)
    {
        Cards = cards;
    }

    internal CardGateRig Cards { get; }

    internal RecordedReplies Replies { get; } = new();

    internal OneTerminal Terminal { get; } = new();

    /// <summary>The forge; it doesn't know the pull request until <see cref="OnForge"/>.</summary>
    internal FakePullRequests Forge { get; } = new(["github.com"]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<BoardWakeRig> Start()
    {
        var rig = new BoardWakeRig(await CardGateRig.Start());
        await rig.Workflow(_events, _eventSlug, Node("checks", "connection_event"), Node("wake", BoardCardWakeBlock.TypeName), Skill("fix", "pr-champion"));
        await rig.Workflow(_stages, _stageSlug, Skill("build", "spec-to-proven-pr"), Skill("review", "review"), Skill("diagnose", "root-cause"), Skill("champion", "pr-champion"), Node("wait_ci", PrWaitBlock.TypeName));
        return rig;
    }

    internal BoardCardWaker Waker()
    {
        var slice = Cards.H.Boards.Slice;
        var views = Cards.H.Boards.Views.Views;
        return new BoardCardWaker(
            Cards.Gate,
            Forge,
            new BoardSettleLookup(views, slice.Store, Cards.H.Progress()),
            new BoardWakeRuns(Cards.Runs, Cards.Workflows),
            new BoardWakeMessenger(Cards.H.Cards(), new CardReplyTargets(views, Cards.Runs, slice.Store, slice.Events, Terminal, new FakeLaunchFiles()), Replies, slice.Callers,
                new CardOwnAgents(views, slice.Store), new CardAgentProof(slice.Clock), new NoWakes()));
    }

    /// <summary>One event run of the workflow and what its wake node decides.</summary>
    internal async Task<Result<BoardWoken>> Red(string sha = Sha) => await Wake(await EventRun(sha), sha);

    internal ValueTask<Result<BoardWoken>> Wake(WorkflowRunId run, string sha = Sha) => Waker().Wake(new BoardWakeAsk(run, _wake, Pr, sha), Token);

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
    internal Task Agent(WorkflowRunId run, string step) => Launched(run.Value, step);

    /// <summary>A live agent linked to the card, with no run.</summary>
    internal async Task LinkedAgent(BoardCardId card)
    {
        await Launched(run: null, step: null);
        _ = (await Cards.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(A.FirstLaunchId)), Token)).Value;
    }

    /// <summary>A second live agent with no run, which a person links to the card.</summary>
    internal async Task PersonsAgent(BoardCardId card)
    {
        var launch = LaunchId.From("LCH-" + new string('b', 32));
        await Launched(run: null, step: null, launch);
        using var person = Cards.H.Boards.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = (await Cards.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(launch)), Token)).Value;
    }

    /// <summary>The token of where a message of the card goes now.</summary>
    internal async Task<string> Destination(BoardCardId card, bool automatic)
    {
        var slice = Cards.H.Boards.Slice;
        var targets = new CardReplyTargets(Cards.H.Boards.Views.Views, Cards.Runs, slice.Store, slice.Events, Terminal, new FakeLaunchFiles());
        return (await targets.Resolve(await Cards.H.Detail(card), automatic, Token)).Value.Token;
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

    /// <summary>Stands in for the reply path: it keeps what it is asked to send.</summary>
    internal sealed class RecordedReplies : IService<ReplyToCardRequest, ReplyToCardResponse>
    {
        internal List<ReplyToCardRequest> Sent { get; } = [];

        internal string Outcome { get; set; } = "delivered";

        public ValueTask<Result<ReplyToCardResponse>> Handle(ReplyToCardRequest request, CancellationToken cancellationToken)
        {
            Sent.Add(request);
            return ValueTask.FromResult<Result<ReplyToCardResponse>>(new ReplyToCardResponse(BoardReplyId.From(request.Reply), Outcome));
        }
    }

    /// <summary>A terminal that takes input unless a test says it does not.</summary>
    internal sealed class OneTerminal : ICardReplyTerminal
    {
        internal bool TakesInput { get; set; } = true;

        public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(TakesInput ? TerminalInput.Ready : TerminalInput.Unknown);

        public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
