using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Views;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Column-to-workflow bindings &amp; `auto_move` (issue #5248, TP-35 &amp; TP-36):
/// proves preview, pinned revision/spec hash/repo, enter/exit/action dispatch, card-linked run, `auto_move` respecting `hands_off`,
/// rapid moves, genuine re-entry, duplicate delivery dedupe, restart persistence, stale revision after graph edit, paused/disabled binding, retry, and self-trigger loop refusal.
/// </summary>
public sealed partial class BoardColumnBindingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Preview_evaluates_filter_and_mapped_inputs_without_writing_and_save_pins_spec_hash()
    {
        var rig = await Rig.Start();
        var req = new SaveBoardBindingRequest(
            BoardCardsHarness.Bugs.Value,
            Column: "In Progress",
            Event: BoardBindingRules.EventEnter,
            Workflow: "bug-to-pr",
            Filter: new BoardBindingFilter(HasIssue: true, IssueKeyPrefix: "ENG-"),
            InputMap: new Dictionary<string, string>(StringComparer.Ordinal) { ["bug"] = "{{card.issueKey}}: {{card.title}}" },
            OutcomeDestination: "In Review");
        var sample = new BoardCardRow(BoardCardId.From("crd-sample"), BoardCardsHarness.Bugs, "To Do", "Crash on empty tab", "ENG-99", PrimaryPr: null, HandsOff: false, Version: 1, rig.Clock.GetUtcNow());

        var preview = await rig.Bindings.Preview(new PreviewBoardBindingRequest(req, sample, FromColumn: "To Do", ToColumn: "In Progress"), Token);

        Assert.True(preview.IsSuccess);
        Assert.True(preview.Value.WouldDispatch);
        Assert.Equal(1, preview.Value.PinnedRevision);
        Assert.StartsWith("sha256:", preview.Value.PinnedSpecHash, StringComparison.Ordinal);
        Assert.NotNull(preview.Value.MappedInputs);
        Assert.Equal("ENG-99: Crash on empty tab", preview.Value.MappedInputs["bug"]);
        Assert.Equal(0, rig.Harness.Count(EventTypes.BoardBindingSaved));

        var saved = await rig.Bindings.Save(req, Token);
        Assert.True(saved.IsSuccess);
        await rig.CatchUp();
        var listed = await rig.Bindings.List(BoardCardsHarness.Bugs, Token);
        var binding = Assert.Single(listed.Value);
        Assert.Equal((preview.Value.PinnedRevision, preview.Value.PinnedSpecHash), (binding.WorkflowRevision, binding.SpecHash));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Entering_bound_column_dispatches_and_links_the_run_on_the_card()
    {
        var rig = await Rig.Start();
        var saved = await rig.Bindings.Save(new SaveBoardBindingRequest(
            BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: "In Review"), Token);
        Assert.True(saved.IsSuccess);
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");

        using (rig.Harness.Boards.Human())
        {
            var move = new MoveBoardCardService(rig.Gate, rig.Cards, rig.Harness.Boards.Slice.Callers, rig.Dispatcher);
            var moved = await move.Handle(new MoveBoardCardRequest(card.Id.Value, "In Progress", card.Version), Token);
            Assert.True(moved.IsSuccess);
        }

        var (_, runId) = Assert.Single(rig.Starter.Started);
        var detail = await rig.Harness.Detail(card.Id);
        Assert.Contains(detail.Links, l => string.Equals(l.Kind, "run", StringComparison.Ordinal) && string.Equals(l.Reference, runId.Value, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Duplicate_delivery_dedupes_genuine_reentry_starts_new_run_and_restart_preserves_dedupe()
    {
        var rig = await Rig.Start();
        _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr"), Token)).Value;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Flaky retry", "ENG-20");
        var entered = (await rig.Cards.Move(new BoardCardMoving(card.Id, "In Progress", card.Version), Token)).Value.Card;
        await rig.CatchUp();

        // First delivery starts 1 run; duplicate delivery of same transition + binding revision dedupes.
        var enter = new BoardBindingTransition(entered.Id, entered.Version, BoardBindingRules.EventEnter, "To Do", "In Progress");
        var first = (await rig.Dispatcher.DispatchDetailed(enter, Token)).Value;
        var dup = (await rig.Dispatcher.DispatchDetailed(enter, Token)).Value;
        Assert.True(Assert.Single(first).Dispatched);
        Assert.True(Assert.Single(dup).Deduplicated);
        _ = Assert.Single(rig.Starter.Started);

        // Restart (rebuild views from ledger + fresh BoardBindings instance): duplicate delivery STILL dedupes.
        await rig.Restart();
        var afterRestart = (await rig.Dispatcher.DispatchDetailed(enter, Token)).Value;
        Assert.True(Assert.Single(afterRestart).Deduplicated);
        _ = Assert.Single(rig.Starter.Started);

        // Genuine re-entry by the person (move out to To Do v3, then back to In Progress v4): dispatches a new run.
        BoardCardRow reentered;
        using (rig.Harness.Boards.Human())
        {
            var left = (await rig.Cards.Move(new BoardCardMoving(entered.Id, "To Do", entered.Version), Token)).Value.Card;
            reentered = (await rig.Cards.Move(new BoardCardMoving(left.Id, "In Progress", left.Version), Token)).Value.Card;
        }

        await rig.CatchUp();
        var second = (await rig.Dispatcher.DispatchDetailed(new BoardBindingTransition(reentered.Id, reentered.Version, BoardBindingRules.EventEnter, "To Do", "In Progress"), Token)).Value;
        Assert.True(Assert.Single(second).Dispatched);
        Assert.Equal(2, rig.Starter.Started.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Self_trigger_loop_and_rapid_stale_moves_are_refused()
    {
        var rig = await Rig.Start();

        // Self-trigger loop refusal at save time (enter In Progress -> OutcomeDestination In Progress).
        var loop = await rig.Bindings.Save(new SaveBoardBindingRequest(
            BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: "In Progress"), Token);
        Assert.Equal(SindriErrors.BoardBindingLoop.Code, loop.Error.Code);

        var binding = (await rig.Bindings.Save(new SaveBoardBindingRequest(
            BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: "In Review"), Token)).Value.Binding;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Race test", "ENG-30");

        // Rapid moves: card moved In Progress (v2) then immediately Drafts (v3) before v2 dispatch runs -> skips stale v2.
        var v2 = (await rig.Cards.Move(new BoardCardMoving(card.Id, "In Progress", card.Version), Token)).Value.Card;
        var v3 = (await rig.Cards.Move(new BoardCardMoving(v2.Id, "Drafts", v2.Version), Token)).Value.Card;
        await rig.CatchUp();
        var rapid = (await rig.Dispatcher.DispatchDetailed(new BoardBindingTransition(card.Id, v2.Version, BoardBindingRules.EventEnter, "To Do", "In Progress"), Token)).Value;
        Assert.Equal(SindriErrors.CardConflict.Code, Assert.Single(rapid).Code);
        Assert.Empty(rig.Starter.Started);

        // Runtime self-trigger loop guard (originBinding == binding.Id).
        var back = (await rig.Cards.Move(new BoardCardMoving(v3.Id, "In Progress", v3.Version), Token)).Value.Card;
        await rig.CatchUp();
        var selfLoop = (await rig.Dispatcher.DispatchDetailed(new BoardBindingTransition(back.Id, back.Version, BoardBindingRules.EventEnter, "Drafts", "In Progress", OriginBinding: binding.Id), Token)).Value;
        Assert.Equal(SindriErrors.BoardBindingLoop.Code, Assert.Single(selfLoop).Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Paused_binding_explicit_retry_stale_revision_and_disable_preserve_card_history()
    {
        var rig = await Rig.Start();
        var binding = (await rig.Bindings.Save(new SaveBoardBindingRequest(
            BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: "In Review"), Token)).Value.Binding;
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "State checks", "ENG-31");
        var moved = (await rig.Cards.Move(new BoardCardMoving(card.Id, "In Progress", card.Version), Token)).Value.Card;
        await rig.CatchUp();

        // Paused binding skips dispatch; resuming allows explicit retry.
        _ = (await rig.Bindings.SetState(new SetBoardBindingStateRequest(BoardCardsHarness.Bugs.Value, binding.Id.Value, Paused: true, Disabled: false), Token)).Value;
        await rig.CatchUp();
        var paused = (await rig.Dispatcher.DispatchDetailed(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventEnter, "To Do", "In Progress"), Token)).Value;
        Assert.Equal("paused", Assert.Single(paused).Code);
        Assert.Empty(rig.Starter.Started);

        _ = (await rig.Bindings.SetState(new SetBoardBindingStateRequest(BoardCardsHarness.Bugs.Value, binding.Id.Value, Paused: false, Disabled: false), Token)).Value;
        await rig.CatchUp();
        var retried = (await rig.Dispatcher.DispatchDetailed(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventEnter, "To Do", "In Progress", RetryAttempt: 1), Token)).Value;
        Assert.True(Assert.Single(retried).Dispatched);
        _ = Assert.Single(rig.Starter.Started);

        // Editing the workflow graph and activating rev 2 changes the spec hash -> pinned binding is refused with SND-BOARD-009.
        await rig.EditAndActivateWorkflow();
        var stale = (await rig.Dispatcher.DispatchDetailed(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventEnter, "To Do", "In Progress", RetryAttempt: 2), Token)).Value;
        Assert.Equal(SindriErrors.BoardBindingStale.Code, Assert.Single(stale).Code);

        // Disabling the binding preserves existing cards and history intact.
        _ = (await rig.Bindings.SetState(new SetBoardBindingStateRequest(BoardCardsHarness.Bugs.Value, binding.Id.Value, Paused: false, Disabled: true), Token)).Value;
        await rig.CatchUp();
        var detail = await rig.Harness.Detail(moved.Id);
        Assert.Equal("In Progress", detail.Card.Column);
        Assert.NotEmpty(detail.History);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Real_graph_run_starter_and_card_automation_gate_dispatch_without_deadlock_and_hands_off_owner_move_succeeds()
    {
        var (rig, _, cards, dispatcher) = await StartLiveGateRig();
        var move = new MoveBoardCardService(rig.Gate, cards, rig.H.Boards.Slice.Callers, dispatcher);
        var cardId = await rig.Card("live-gate");
        var before = await rig.Row(cardId);

        // MoveBoardCardService -> BoardBindingDispatcher -> real GraphRunStarter.Start -> CardAutomationGate.Automated must NOT deadlock!
        using (rig.H.Boards.Human())
        {
            var moved = await move.Handle(new MoveBoardCardRequest(cardId.Value, "In Progress", before.Version), Token).AsTask().WaitAsync(TimeSpan.FromSeconds(5), Token);
            Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        }

        _ = Assert.Single(rig.Launcher.Launched);

        // Owner moving a hands_off card succeeds cleanly while skipping bound workflows.
        var hoId = await rig.Card("hands-off-owner-move");
        var hoRow = await rig.Row(hoId);
        _ = (await cards.SetHandsOff(new BoardCardFlagging(hoId, HandsOff: true, hoRow.Version), Token)).Value;
        await rig.H.Boards.CatchUp();
        var hoFresh = await rig.Row(hoId);
        using (rig.H.Boards.Human())
        {
            var movedHo = await move.Handle(new MoveBoardCardRequest(hoId.Value, "In Progress", hoFresh.Version), Token);
            Assert.True(movedHo.IsSuccess, movedHo.IsError ? movedHo.Error.ToString() : null);
            Assert.Equal("In Progress", movedHo.Value.Card.Column);
        }

        _ = Assert.Single(rig.Launcher.Launched);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Transient_start_failure_does_not_poison_dedupe_and_retry_dispatches_cleanly()
    {
        var (rig, bindings, cards, _) = await StartLiveGateRig();
        var flakyDispatcher = new BoardBindingDispatcher(bindings, new FlakyStarter(rig.Starter, failOnce: true), cards, rig.Gate, new RecordingColumnSkills(), new CardHistoryEntries());
        var retryCardId = await rig.Card("transient-outage");
        var retryBefore = await rig.Row(retryCardId);
        var retryEntered = (await cards.Move(new BoardCardMoving(retryCardId, "In Progress", retryBefore.Version), Token)).Value.Card;
        await rig.H.Boards.CatchUp();

        var transition = new BoardBindingTransition(retryEntered.Id, retryEntered.Version, BoardBindingRules.EventEnter, retryBefore.Column, "In Progress");
        Assert.True((await flakyDispatcher.DispatchDetailed(transition, Token)).IsError);

        var secondAttempt = await flakyDispatcher.DispatchDetailed(transition, Token);
        Assert.True(secondAttempt.IsSuccess, secondAttempt.IsError ? secondAttempt.Error.ToString() : null);
        Assert.True(Assert.Single(secondAttempt.Value).Dispatched);
        _ = Assert.Single(rig.Launcher.Launched);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Sqlite_view_board_bindings_migration_0020_persists_and_queries_use_idx_board_bindings_board()
    {
        using var home = new TempHome();
        var harness = await BoardCardsHarness.Start();
        var boardId = BoardId.From("brd-sqlite");
        var saved = new BoardBindingSaved(
            BoardBindingId.From("bnd-sqlite-1"), boardId, "In Progress", BoardBindingRules.EventEnter, ActionName: null, Filter: null,
            WorkflowSlug.From("bug-to-pr"), WorkflowRevision: 1, SpecHash: "sha256:" + new string('a', 64), Repo: null, InputMap: null, OutcomeDestination: "In Review", Revision: 1);
        var entry = harness.Boards.Slice.Events.Entry(EventTypes.BoardBindingSaved, saved, "sqlite-binding-1");
        _ = (await harness.Boards.Slice.Store.Append(entry, harness.Boards.Slice.Held.Current!, Token)).Value;
        var recorded = (await harness.Boards.Slice.Store.ByKey("sqlite-binding-1", Token)).Value!;

        using (var first = new SqliteViews(home.Path))
        {
            _ = (await first.Store.Open(ViewSchema.Version, Token)).Value;
            _ = (await first.Store.Apply([recorded], [new BoardsProjection(harness.Boards.Slice.Events)], KnownInstants.Epoch, Token)).Value;
        }

        using (var reopened = new SqliteViews(home.Path))
        {
            var rows = (await reopened.Reader.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, boardId.Value, Token)).Value;
            var loaded = Assert.Single(rows);
            Assert.Equal((saved.Id, saved.Workflow, saved.SpecHash), (loaded.Id, loaded.Workflow, loaded.SpecHash));
        }

        Assert.Contains(await ExplainBoardBindingsQuery(home.Path, boardId.Value), static line => line.Contains("view_board_bindings_board", StringComparison.Ordinal));
    }

    private static async Task<(CardGateRig Rig, BoardBindings Bindings, BoardCards Cards, BoardBindingDispatcher Dispatcher)> StartLiveGateRig()
    {
        var rig = await CardGateRig.Start();
        var spec = new GraphSpec(Version: 1, Name: "Bug to PR", Description: null, Concurrency: "one-per-workflow", Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, Config: [])], Edges: []);
        var wfId = WorkflowId.From("WF-00000000000000000000000000000042");
        _ = (await rig.Workflows.Create(wfId, WorkflowSlug.From("bug-to-pr"), spec, "owner", Token)).Value;
        _ = (await rig.Workflows.Activate(wfId, 1, Token)).Value;

        var cards = rig.H.Cards(rig.Gate);
        var bindings = new BoardBindings(rig.H.Boards.Views.Views, rig.H.Boards.Slice.Store, rig.H.Boards.Slice.Held, rig.H.Boards.Slice.Events, rig.H.Boards.Views.Progress, rig.Workflows, rig.H.Boards.Slice.Clock);
        _ = (await bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Work.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr"), Token)).Value;
        await rig.H.Boards.CatchUp();
        return (rig, bindings, cards, new BoardBindingDispatcher(bindings, rig.Starter, cards, rig.Gate, new RecordingColumnSkills(), new CardHistoryEntries()));
    }

    private static async Task<List<string>> ExplainBoardBindingsQuery(string homePath, string boardId)
    {
        using var conn = new SqliteConnection($"Data Source={Path.Combine(homePath, "views.db")};Mode=ReadOnly");
        await conn.OpenAsync(Token);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "EXPLAIN QUERY PLAN SELECT key, row_json FROM view_board_bindings WHERE board = $board";
        _ = cmd.Parameters.AddWithValue("$board", boardId);
        List<string> details = [];
        await using var reader = await cmd.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
        {
            details.Add(reader.GetString(3));
        }

        return details;
    }

    private sealed class FlakyStarter(IGraphRunStarter inner, bool failOnce) : IGraphRunStarter
    {
        private bool _shouldFail = failOnce;

        public ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            if (_shouldFail)
            {
                _shouldFail = false;
                return ValueTask.FromResult<Result<GraphStart>>(SindriErrors.ViewsBehind.With("Simulated transient Temporal outage"));
            }

            return inner.Start(request, cancellationToken);
        }
    }

    private sealed partial class Rig
    {
        private readonly WorkflowId _workflowId = WorkflowId.From("WF-00000000000000000000000000000001");
        private int _cards;

        private Rig(BoardCardsHarness harness, InMemoryWorkflowStore workflows, RecordingStarter starter)
        {
            Harness = harness;
            Workflows = workflows;
            Starter = starter;
            Gate = harness.Gate();
            Cards = harness.Cards(Gate);
            Bindings = BuildBindings();
            Dispatcher = BuildDispatcher();
            Outcomes = BuildOutcomes();
        }

        internal BoardCardsHarness Harness { get; }

        internal InMemoryWorkflowRunStore Runs => Starter.Runs;

        internal FakeCardRuns CardRuns { get; } = new();

        internal ICardRuns? Port { get; private set; }

        // the real starter and card-runs port over one run store, for the tests that go all the way
        internal void UseRealRuns(IGraphRunStarter real, ICardRuns port)
        {
            Starter.Real = real;
            Port = port;
            Dispatcher = BuildDispatcher();
            Outcomes = BuildOutcomes();
        }

        internal BoardRunOutcomes Outcomes { get; private set; }

        internal InMemoryWorkflowStore Workflows { get; }

        internal RecordingStarter Starter { get; }

        internal CardAutomationGate Gate { get; private set; }

        internal BoardCards Cards { get; private set; }

        internal BoardBindings Bindings { get; private set; }

        internal BoardBindingDispatcher Dispatcher { get; private set; }

        internal TimeProvider Clock => Harness.Boards.Slice.Clock;

        internal static async Task<Rig> Start()
        {
            var harness = await BoardCardsHarness.Start();
            var workflows = new InMemoryWorkflowStore(harness.Boards.Slice.Clock);
            var rig = new Rig(harness, workflows, new RecordingStarter(new InMemoryWorkflowRunStore(harness.Boards.Slice.Clock), harness.Boards.Slice.Clock));
            var spec = SampleSpec("Bug to PR v1");
            _ = (await workflows.Create(rig._workflowId, WorkflowSlug.From("bug-to-pr"), spec, "owner", Token)).Value;
            _ = (await workflows.Activate(rig._workflowId, 1, Token)).Value;
            return rig;
        }

        internal Task CatchUp() => Harness.Boards.CatchUp();

        internal async Task Restart()
        {
            _ = (await Harness.Boards.Views.Views.Reset([ViewNames.Boards, ViewNames.BoardBindings, ViewNames.BoardCards, ViewNames.BoardCardHistory], ViewSchema.Version, Clock.GetUtcNow(), 0, Token)).Value;
            await Harness.Boards.CatchUp();
            _ = (await Harness.Boards.Views.Views.FinishRebuild(Token)).Value;
            Gate = Harness.Gate();
            Cards = Harness.Cards(Gate);
            Bindings = BuildBindings();
            Dispatcher = BuildDispatcher();
            Outcomes = BuildOutcomes();
        }

        internal async Task<BoardCardRow> AddCard(BoardId board, string column, string title, string issueKey)
        {
            var source = BoardCardIds.Local(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"binding-card-{++_cards}"));
            var written = (await Cards.Upsert(new BoardCardUpsert(board, source, title, issueKey, column), Token)).Value;
            await CatchUp();
            return written.Card;
        }

        internal async Task EditAndActivateWorkflow()
        {
            var rev2 = (await Workflows.Save(_workflowId, 1, SampleSpec("Bug to PR v2 edited"), "owner", Token)).Value;
            _ = (await Workflows.Activate(_workflowId, rev2.Revision, Token)).Value;
        }

        private BoardBindings BuildBindings() =>
            new(Harness.Boards.Views.Views, Harness.Boards.Slice.Store, Harness.Boards.Slice.Held, Harness.Boards.Slice.Events,
                Harness.Progress(), Workflows, Clock);   // why: the bare status waits on the fake clock, which nobody advances, so a save right after a save would hang

        internal RecordingColumnSkills Columns { get; } = new();

        private BoardBindingDispatcher BuildDispatcher() =>
            new(Bindings, Starter, Cards, Gate, Columns, new CardHistoryEntries(), Port ?? CardRuns);

        private BoardRunOutcomes BuildOutcomes() => new(Bindings, Runs, Workflows, Cards, Gate, Dispatcher, new BoardRunPass());

        internal static GraphSpec SampleSpec(string name) => new(
            Version: 1,
            Name: name,
            Description: null,
            Concurrency: null,
            Resources: null,
            Nodes:
            [
                new GraphNode(NodeId.From("start"), "manual", Title: null, Config: [], OnFailure: null),
                new GraphNode(NodeId.From("done"), "notify", Title: null, Config: new JsonObject { ["title"] = name }, OnFailure: null),
                new GraphNode(NodeId.From("ended"), "run_outcome", Title: null, Config: [], OnFailure: null),
            ],
            Edges: [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("done")), new GraphEdge(NodeId.From("done"), Output: null, NodeId.From("ended"))]);
    }

    private sealed class RecordingStarter(InMemoryWorkflowRunStore runs, TimeProvider clock) : IGraphRunStarter
    {
        internal List<(GraphStartRequest Request, WorkflowRunId RunId)> Started { get; } = [];

        // every place taken and a spec that lets no run wait
        internal bool Busy { get; set; }

        // The runs the starter began, each with the trigger the binding wrote: what the outcome step reads (issue 5567).
        internal InMemoryWorkflowRunStore Runs { get; } = runs;

        internal IGraphRunStarter? Real { get; set; }

        public async ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            if (Real is not null)
            {
                return await Real.Start(request, cancellationToken);
            }

            var runId = WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence);
            if (Busy)
            {
                return new GraphStart(GraphStartKind.Skipped, runId);
            }

            Started.Add((request, runId));
            _ = await Runs.Insert(new WorkflowRun(runId, request.Workflow, request.Revision, request.Trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, clock.GetUtcNow(), EndedAt: null), cancellationToken);
            return new GraphStart(GraphStartKind.Started, runId);
        }
    }
}
