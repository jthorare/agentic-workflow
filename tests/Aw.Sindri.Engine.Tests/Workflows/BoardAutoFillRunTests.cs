using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Expressions;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Ops;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Schedule;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>The 'board-auto-fill' starter template through the real Temporal GraphWorkflow engine over <see cref="FakeBoardWritePort"/>.</summary>
[Lane(TestLane.Integration)]
public sealed class BoardAutoFillRunTests
{
    private const string ScheduleTrigger = """{"kind":"schedule","scheduledFor":"2026-12-29T12:00:00Z","localDate":"2026-12-29","weekday":"Tuesday"}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Engine_runs_board_auto_fill_and_moves_oldest_movable_backlog_card_skipping_hands_off()
    {
        var board = await BoardState.Create();
        _ = await board.AddCard("In Progress", "Active work", "b-1");
        _ = await board.AddCard("Backlog", "Owner reserved", "q-1", handsOff: true);
        var next = await board.AddCard("Backlog", "Ready to build", "q-2");

        var spec = ConfigureBoard(board.BoardId);
        await using var rig = await GraphRig.StartAsync([
            new ScheduleBlock(),
            new BoardListCardsBlock(board.Views, board.Slice.Store, board.Progress),
            new BoardCardMoveBlock(board.Port),
        ]);
        var workflow = await rig.Define(spec);
        var run = (await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.OnePerWorkflow, ScheduleTrigger)).RunId;

        var final = await rig.Final(run);

        Assert.True(final.Status == WorkflowRunStatus.Succeeded, final.Error);
        var moved = Assert.Single(board.Port.Moves);
        Assert.Equal(new BoardCardToMove(next, "In Progress"), moved);
        Assert.Equal(next.Value, (await rig.NodeOutput(run, "move"))!["cardId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Engine_runs_board_auto_fill_and_moves_nothing_when_at_target_concurrency()
    {
        var board = await BoardState.Create();
        _ = await board.AddCard("In Progress", "Busy 1", "b-1");
        _ = await board.AddCard("In Progress", "Busy 2", "b-2");
        _ = await board.AddCard("In Progress", "Busy 3", "b-3");
        _ = await board.AddCard("Backlog", "Waiting", "q-1");

        var spec = ConfigureBoard(board.BoardId);
        await using var rig = await GraphRig.StartAsync([
            new ScheduleBlock(),
            new BoardListCardsBlock(board.Views, board.Slice.Store, board.Progress),
            new BoardCardMoveBlock(board.Port),
        ]);
        var workflow = await rig.Define(spec);
        var run = (await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.OnePerWorkflow, ScheduleTrigger)).RunId;

        var final = await rig.Final(run);

        Assert.True(final.Status == WorkflowRunStatus.Succeeded, final.Error);
        Assert.False((await rig.NodeOutput(run, "room"))!["result"]!.GetValue<bool>());
        Assert.Empty(board.Port.Moves);
    }

    private static GraphSpec ConfigureBoard(BoardId board)
    {
        var template = GraphTemplates.Find("board-auto-fill");
        Assert.NotNull(template);
        var validator = new GraphValidator(new GraphValidationContext(
            new GraphBlockRegistry([
                new ScheduleBlock(),
                new ConditionBlock(),
                new BoardListCardsBlock(views: null!, ledger: null!, progress: null!),
                new BoardCardMoveBlock(new FakeBoardWritePort()),
            ]).Types,
            new KnownWorld(),
            (cron, zone) => CronExpression.TryParse(cron, zone, out _, out var problem) ? null : problem,
            text => ConditionExpression.TryParse(text, out var expression, out var error) ? new ConditionParse(Error: null, expression!.References) : new ConditionParse(error, [])));
        var applied = GraphOps.Apply(template.Spec, baseRevision: 1, currentRevision: 1, [
            new SetConfigOp(NodeId.From("busy"), "board", JsonValue.Create(board.Value)),
            new SetConfigOp(NodeId.From("backlog"), "board", JsonValue.Create(board.Value)),
        ], validator);
        Assert.True(applied.IsSuccess, applied.IsError ? applied.Error.ToString() : null);
        return applied.Value;
    }

    private sealed class KnownWorld : IGraphWorld
    {
        public GraphLookup Repo(string name) => GraphLookup.Known;

        public GraphLookup Connection(string name) => GraphLookup.Known;

        public GraphLookup Memory(string name) => GraphLookup.Known;
    }

    private sealed class BoardState
    {
        private readonly IReadOnlyList<IProjection> _projections;
        private long _sequence;

        private BoardState(SliceHarness slice, InMemoryViewStore views, ProjectorProgress progress, FakeBoardWritePort port, BoardId boardId)
        {
            Slice = slice;
            Views = views;
            Progress = progress;
            Port = port;
            BoardId = boardId;
            _projections = [new BoardsProjection(slice.Events), new BoardCardsProjection(slice.Events)];
        }

        public SliceHarness Slice { get; }

        public InMemoryViewStore Views { get; }

        public ProjectorProgress Progress { get; }

        public FakeBoardWritePort Port { get; }

        public BoardId BoardId { get; }

        public static async Task<BoardState> Create()
        {
            var slice = new SliceHarness();
            var views = new InMemoryViewStore(SliceHarness.Json);
            var progress = new ProjectorProgress(slice.Clock);
            progress.Publish(new ViewsStatus(0, 0, ProjectedAt: null, Rebuilding: false, Stalled: false, StalledAt: null, StalledType: null));
            var port = new FakeBoardWritePort();
            var made = (await port.CreateBoard(new BoardToCreate("Work", Repo: "owner/app"), Token)).Value;
            var state = new BoardState(slice, views, progress, port, made.BoardId);
            await state.Fold(EventTypes.BoardCreated, new BoardCreated(made.BoardId, made.Name, DefaultBoard.Columns, made.Repo));
            return state;
        }

        public async Task<BoardCardId> AddCard(string column, string title, string localKey, bool handsOff = false)
        {
            Slice.Clock.Advance(TimeSpan.FromSeconds(1));
            var made = (await Port.UpsertCard(new BoardCardToUpsert(BoardId, title, Column: column, LocalKey: localKey), Token)).Value;
            await Fold(EventTypes.BoardCardAdded, new BoardCardAdded(made.CardId, BoardId, made.Column, title, IssueKey: null, PrimaryPr: null));
            if (handsOff)
            {
                Port.SetHandsOff(made.CardId, handsOff: true);
                await Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(made.CardId, HandsOff: true, Version: 2));
            }

            return made.CardId;
        }

        private async Task Fold<TPayload>(string type, TPayload payload)
        {
            _ = (await Views.Open(ViewSchema.Version, Token)).Value;
            var sequence = ++_sequence;
            var entry = Slice.Events.Entry(type, payload, string.Create(CultureInfo.InvariantCulture, $"{type}:{sequence}"));
            var recorded = new LedgerEvent(sequence, Epoch: 1, entry.Envelope, entry.IdempotencyKey, entry.Item);
            var applied = (await Views.Apply([recorded], _projections, Slice.Clock.GetUtcNow(), Token)).Value;
            Assert.Null(applied.Stall);
            Progress.Publish(new ViewsStatus(sequence, sequence, Slice.Clock.GetUtcNow(), Rebuilding: false, Stalled: false, StalledAt: null, StalledType: null));
        }
    }
}
