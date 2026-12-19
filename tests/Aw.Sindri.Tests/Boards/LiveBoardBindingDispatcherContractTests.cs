using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Contract suite against the live <see cref="BoardBindingDispatcher"/> wired to real <see cref="CardAutomationGate"/> and <see cref="BoardBindings"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class LiveBoardBindingDispatcherContractTests : BoardBindingDispatcherContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override async ValueTask<(IBoardBindingDispatcher Dispatcher, BoardCardRow ActiveCard, BoardCardRow HandsOffCard, BoardBindingId Binding)> Create(bool autoMove = false)
    {
        var harness = await BoardCardsHarness.Start();
        var workflows = new InMemoryWorkflowStore(harness.Boards.Slice.Clock);
        var wfId = WorkflowId.From("WF-00000000000000000000000000000099");
        var spec = new GraphSpec(Version: 1, Name: "Contract WF", Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, Config: [])], Edges: []);
        _ = (await workflows.Create(wfId, WorkflowSlug.From("contract-wf"), spec, "owner", Token)).Value;
        _ = (await workflows.Activate(wfId, 1, Token)).Value;

        var gate = harness.Gate();
        var cards = harness.Cards(gate);
        var bindings = new BoardBindings(harness.Boards.Views.Views, harness.Boards.Slice.Store, harness.Boards.Slice.Held, harness.Boards.Slice.Events, new BoardCardsHarness.Folding(harness, lag: 0), workflows, harness.Boards.Slice.Clock);
        var saved = (await bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "contract-wf", OutcomeDestination: "In Review"), Token)).Value.Binding;
        if (autoMove)
        {
            _ = (await bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: true), Token)).Value;
        }

        var active = (await cards.Upsert(new BoardCardUpsert(BoardCardsHarness.Bugs, BoardCardIds.Local("c-active"), "Active", "ENG-1", "In Progress"), Token)).Value.Card;
        var hoRaw = (await cards.Upsert(new BoardCardUpsert(BoardCardsHarness.Bugs, BoardCardIds.Local("c-ho"), "HandsOff", "ENG-2", "In Progress"), Token)).Value.Card;
        var handsOff = (await cards.SetHandsOff(new BoardCardFlagging(hoRaw.Id, HandsOff: true, hoRaw.Version), Token)).Value.Card;
        await harness.Boards.CatchUp();

        var dispatcher = new BoardBindingDispatcher(bindings, _starter, cards, gate);
        return (dispatcher, active, handsOff, saved.Id);
    }

    private readonly StubStarter _starter = new();

    [Fact]
    public async Task Dispatched_trigger_payload_always_stamps_cardId_title_and_issueKey()
    {
        var (dispatcher, card, _, _) = await Create();
        var transition = new BoardBindingTransition(card.Id, card.Version, BoardBindingRules.EventEnter, "To Do", "In Progress");

        var dispatched = await dispatcher.DispatchTransition(transition, Token);

        Assert.True(dispatched.IsSuccess);
        var started = Assert.Single(_starter.Started);
        using var doc = System.Text.Json.JsonDocument.Parse(started.Trigger);
        var payload = doc.RootElement.GetProperty("payload");
        Assert.Equal(card.Id.Value, payload.GetProperty("cardId").GetString());
        Assert.Equal("Active", payload.GetProperty("title").GetString());
        Assert.Equal("ENG-1", payload.GetProperty("issueKey").GetString());
    }

    private sealed class StubStarter : IGraphRunStarter
    {
        public List<GraphStartRequest> Started { get; } = [];

        public ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            Started.Add(request);
            return ValueTask.FromResult(Results.Success(new GraphStart(GraphStartKind.Started, WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence))));
        }
    }
}
