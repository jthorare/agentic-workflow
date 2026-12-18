using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.CancelWorkflowRun;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The card gate with everything it guards, as one process wires it (boards spec REQ-9): the card writer over an in-memory ledger and views, the real run starter with the real
/// per-card lock, the run rows, the real cancel slice behind the card-runs port, and the hands-off and move slices. <see cref="Restart"/> is a new process over the same ledger,
/// views and run rows.
/// </summary>
internal sealed class CardGateRig
{
    internal static readonly WorkflowId Workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    internal static readonly WorkflowSlug Slug = WorkflowSlug.From("board-plan-build");

    private CardGateRig(BoardCardsHarness cards)
    {
        H = cards;
        Workflows = new InMemoryWorkflowStore(cards.Boards.Slice.Clock);
        Runs = new InMemoryWorkflowRunStore(cards.Boards.Slice.Clock);
        Gate = cards.Gate();
        Starter = StarterOn(Gate);
    }

    internal BoardCardsHarness H { get; }

    internal InMemoryWorkflowStore Workflows { get; }

    internal InMemoryWorkflowRunStore Runs { get; }

    internal PausingRunLauncher Launcher { get; } = new();

    internal FakeGraphRunCanceller Canceller { get; } = new();

    internal CardAutomationGate Gate { get; private set; }

    internal GraphRunStarter Starter { get; private set; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<CardGateRig> Start()
    {
        var rig = new CardGateRig(await BoardCardsHarness.Start());
        var spec = new GraphSpec(Version: 1, Name: "Board plan", Description: null, Concurrency: "unlimited", Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        _ = (await rig.Workflows.Create(Workflow, Slug, spec, "owner", Token)).Value;
        return rig;
    }

    /// <summary>The trigger a hand start of a card-bound workflow records; null names no card.</summary>
    internal static string Trigger(BoardCardId? card) =>
        card is { } bound ? "{\"kind\":\"manual\",\"payload\":{\"cardId\":\"" + bound.Value + "\",\"version\":1},\"by\":\"owner\"}" : "{\"kind\":\"manual\",\"payload\":{\"repo\":\"api\"},\"by\":\"owner\"}";

    internal static WorkflowRunId Run(int occurrence) => WorkflowRunId.Of(Slug, 1, occurrence);

    /// <summary>A new process: a new lock and a new starter. The ledger, the views and the run rows stay.</summary>
    internal void Restart()
    {
        Gate = H.Gate();
        Starter = StarterOn(Gate);
    }

    /// <summary>A card on the Work board, in its first column, not hands-off.</summary>
    internal async Task<BoardCardId> Card(string key) =>
        (await H.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local(key), "Card " + key), Token)).Value.Card.Id;

    internal async Task<BoardCardRow> Row(BoardCardId card) => (await H.Detail(card)).Card;

    /// <summary>One trigger through the real starter.</summary>
    internal ValueTask<Result<GraphStart>> Fire(BoardCardId? card, int occurrence, GraphConcurrency mode = GraphConcurrency.Unlimited) =>
        Starter.Start(new GraphStartRequest(Workflow, Slug, Revision: 1, occurrence, Trigger(card), mode), Token);

    internal CardRunsPort CardRuns() =>
        new(Runs, new CancelWorkflowRunService(Runs, Canceller, H.Boards.Slice.Store, H.Boards.Slice.Held, H.Boards.Slice.Events));

    internal SetBoardCardHandsOffService HandsOff() => new(Gate, H.Cards(Gate), new BoardCardRunStop(CardRuns()), H.Boards.Slice.Callers);

    internal MoveBoardCardService Move() => new(Gate, H.Cards(Gate), H.Boards.Slice.Callers);

    internal BoardHandsOffSweep Sweep(ICardAutomationGate? gate = null) =>
        new(H.Boards.Views.Views, H.Boards.Slice.Store, new FoldingProgress(H), gate ?? Gate, new BoardCardRunStop(CardRuns()));

    /// <summary>A queued run of the workflow, put in the queue without a trigger.</summary>
    internal async Task<WorkflowRunId> Queued(BoardCardId? card, int occurrence)
    {
        var run = new WorkflowRun(Run(occurrence), Workflow, 1, Trigger(card), WorkflowRunStatus.Queued, Outputs: null, Error: null, ItemId: null, H.Boards.Slice.Clock.GetUtcNow(), EndedAt: null);
        return (await Runs.Insert(run, Token)).Value.Id;
    }

    /// <summary>An active workflow other workflows may call.</summary>
    internal async Task<WorkflowId> Callable(string slug, int number)
    {
        var id = WorkflowId.From("WF-" + number.ToString("D32", CultureInfo.InvariantCulture));
        var spec = new GraphSpec(Version: 1, Name: slug, Description: null, Concurrency: "unlimited", Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "workflow_call", Title: null, [])], Edges: []);
        _ = (await Workflows.Create(id, WorkflowSlug.From(slug), spec, "owner", Token)).Value;
        _ = (await Workflows.Activate(id, 1, Token)).Value;
        return id;
    }

    /// <summary>What a 'run_workflow' node of <paramref name="caller"/> does: the real caller over the real starter.</summary>
    internal ValueTask<Result<GraphCalled>> Call(WorkflowRunId caller, string target, JsonObject? payload = null) =>
        new GraphWorkflowCaller(Workflows, Runs, Starter, H.Boards.Slice.Profiles, H.Boards.Slice.Clock)
            .Start(new GraphCall(caller, NodeId.From("call"), Index: 0, WorkflowSlug.From(target), payload, Depth: 1), Token);

    /// <summary>The real starter over the rig's run rows, with a card gate of the test's choice.</summary>
    internal GraphRunStarter StarterOn(ICardAutomationGate gate) =>
        new(Runs, Launcher, new GraphMirror(H.Boards.Slice.Store, H.Boards.Slice.Held, H.Boards.Slice.Events), H.Boards.Slice.Clock, NullLogger<GraphRunStarter>.Instance, gate);

    private sealed class FoldingProgress(BoardCardsHarness harness) : IProjectorStatus
    {
        public ViewsStatus Current => harness.Boards.Views.Progress.Current;

        public async ValueTask<Result<Unit>> WaitFor(long sequence, TimeSpan limit, CancellationToken cancellationToken)
        {
            await harness.Boards.CatchUp();
            return Unit.Value;
        }
    }
}
