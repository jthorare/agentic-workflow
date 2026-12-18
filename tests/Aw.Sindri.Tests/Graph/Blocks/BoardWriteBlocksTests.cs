using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Boards;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>
/// The 'board_create' and 'board_card_upsert' workflow blocks (boards Ph3d): config validation through <see cref="GraphValidator"/>,
/// runtime Execute guards, test-mode fencing through <see cref="GraphFence.BoardWrites"/>, and live writes through <see cref="WorkflowBoardWriter"/>
/// attributed to 'service:workflow' while honouring <see cref="ICardAutomationGate"/> hands-off refusals.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardWriteBlocksTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static WorkflowBoardWriter Writer(BoardCardsHarness h, ICardAutomationGate? gate = null)
    {
        var cardGate = gate ?? new CardAutomationGate(h.Boards.Views.Reader, h.Boards.Slice.Store, h.Boards.Views.Progress);
        var creator = new WorkflowBoardCreator(h.Boards.Create(), h.Boards.Slice.Callers, new CommandGateAccess(new CommandGateLock(), TimeProvider.System), h.Boards.Slice.Store, h.Boards.Views.Progress);
        var upserter = new WorkflowBoardCardUpserter(new UpsertBoardCardService(h.Cards(cardGate), h.Boards.Slice.Callers), h.Boards.Slice.Callers, cardGate, h.Boards.Views.Reader, h.Boards.Slice.Store, h.Boards.Views.Progress);
        return new WorkflowBoardWriter(creator, upserter);
    }

    [Fact]
    public async Task Board_create_creates_a_board_and_exposes_board_id_name_and_repo()
    {
        var port = new FakeBoardWritePort();
        var block = new BoardCreateBlock(port);

        var result = await block.Execute(BlockFakes.Context(new JsonObject { ["name"] = "  Release 12  ", ["repo"] = " web " }), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal("brd_0000000000000001", result.Value.Outputs["boardId"]!.GetValue<string>());
        Assert.Equal("Release 12", result.Value.Outputs["name"]!.GetValue<string>());
        Assert.Equal("web", result.Value.Outputs["repo"]!.GetValue<string>());
        var call = Assert.Single(port.Boards);
        Assert.Equal(("Release 12", "web"), (call.Name, call.Repo));
    }

    [Fact]
    public async Task Board_create_and_board_card_upsert_runtime_execute_guards_reject_blank_or_invalid_inputs()
    {
        var port = new FakeBoardWritePort();
        var createBlock = new BoardCreateBlock(port);
        var cardBlock = new BoardCardUpsertBlock(port);

        var emptyName = await createBlock.Execute(BlockFakes.Context(new JsonObject { ["name"] = "   " }), Token);
        var missingBoard = await cardBlock.Execute(BlockFakes.Context(new JsonObject { ["board"] = "   ", ["title"] = "X" }), Token);
        var invalidBoard = await cardBlock.Execute(BlockFakes.Context(new JsonObject { ["board"] = "not-a-board", ["title"] = "X" }), Token);
        var emptyTitle = await cardBlock.Execute(BlockFakes.Context(new JsonObject { ["board"] = "brd_0000000000000001", ["title"] = "   " }), Token);

        Assert.All([emptyName, missingBoard, invalidBoard, emptyTitle], static r => Assert.Equal(SindriErrors.GraphBlockFailed.Code, r.Error.Code));
        Assert.Empty(port.Boards);
        Assert.Empty(port.Cards);
    }

    [Fact]
    public async Task Board_card_upsert_writes_through_the_port_and_validates_config_through_graph_validator()
    {
        var port = new FakeBoardWritePort();
        var board = (await port.CreateBoard(new BoardToCreate("Work"), Token)).Value.BoardId;
        var block = new BoardCardUpsertBlock(port);

        var ok = await block.Execute(BlockFakes.Context(new JsonObject
        {
            ["board"] = board.Value,
            ["title"] = "  Ship it ",
            ["column"] = "In Progress",
            ["localKey"] = "ship-1",
            ["issueKey"] = "AW-4912",
        }), Token);

        Assert.True(ok.IsSuccess, ok.IsError ? ok.Error.ToString() : null);
        Assert.Equal(board.Value, ok.Value.Outputs["boardId"]!.GetValue<string>());
        Assert.Equal("In Progress", ok.Value.Outputs["column"]!.GetValue<string>());
        Assert.Equal(1L, ok.Value.Outputs["version"]!.GetValue<long>());
        Assert.True(ok.Value.Outputs["changed"]!.GetValue<bool>());

        var blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal)
        {
            ["board_create"] = new BoardCreateBlock(port),
            ["board_card_upsert"] = block,
        };
        var validator = GraphFixtures.Validator(blocks: blocks);

        var badBoardSpec = GraphFixtures.Spec(
            [GraphFixtures.Trigger("start"), new(NodeId.From("add"), "board_card_upsert", Title: null, new JsonObject { ["board"] = "not a board", ["title"] = "x" })],
            [GraphFixtures.Edge("start", "add")]);
        var bothKeysSpec = GraphFixtures.Spec(
            [GraphFixtures.Trigger("start"), new(NodeId.From("add"), "board_card_upsert", Title: null, new JsonObject { ["board"] = board.Value, ["title"] = "x", ["linearIssue"] = "abc", ["localKey"] = "k" })],
            [GraphFixtures.Edge("start", "add")]);
        var missingNameSpec = GraphFixtures.Spec(
            [GraphFixtures.Trigger("start"), new(NodeId.From("mk"), "board_create", Title: null, new JsonObject())],
            [GraphFixtures.Edge("start", "mk")]);

        var badBoardResult = validator.Validate(badBoardSpec, GraphMode.Activate);
        var bothKeysResult = validator.Validate(bothKeysSpec, GraphMode.Activate);
        var missingNameResult = validator.Validate(missingNameSpec, GraphMode.Activate);

        Assert.False(badBoardResult.Passed);
        Assert.Contains(badBoardResult.Findings, static f => f.Field == "config.board");
        Assert.False(bothKeysResult.Passed);
        Assert.Contains(bothKeysResult.Findings, static f => f.Field == "config.localKey");
        Assert.False(missingNameResult.Passed);
        Assert.Contains(missingNameResult.Findings, static f => f.Field == "config.name");
    }

    [Fact]
    public async Task Graph_fence_records_would_have_and_never_calls_the_real_port_in_test_mode()
    {
        var real = new FakeBoardWritePort();
        var fenced = GraphFence.BoardWrites(real);
        var sink = GraphTestRecorder.Begin();
        try
        {
            var madeBoard = await new BoardCreateBlock(fenced).Execute(BlockFakes.Context(new JsonObject { ["name"] = "Dry Run Board", ["repo"] = "web" }), Token);
            var madeCard = await new BoardCardUpsertBlock(fenced).Execute(BlockFakes.Context(new JsonObject { ["board"] = "brd_test_0000000000", ["title"] = "Dry Run Card", ["column"] = "Drafts" }), Token);

            Assert.True(madeBoard.IsSuccess, madeBoard.IsError ? madeBoard.Error.ToString() : null);
            Assert.True(madeCard.IsSuccess, madeCard.IsError ? madeCard.Error.ToString() : null);
        }
        finally
        {
            GraphTestRecorder.End();
        }

        Assert.Empty(real.Boards);
        Assert.Empty(real.Cards);
        Assert.Equal(2, sink.Count);
        Assert.Contains("would have: create board 'Dry Run Board' for 'web'", sink[0], StringComparison.Ordinal);
        Assert.Contains("would have: upsert board card 'Dry Run Card' on 'brd_test_0000000000'", sink[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Workflow_board_writer_writes_real_boards_and_cards_as_service_workflow_and_obeys_hands_off()
    {
        var h = await BoardCardsHarness.Start();
        var writer = Writer(h);

        var board = await writer.CreateBoard(new BoardToCreate("Workflow Board", "web"), Token);
        Assert.True(board.IsSuccess, board.IsError ? board.Error.ToString() : null);
        await h.Boards.CatchUp();

        var card = await writer.UpsertCard(new BoardCardToUpsert(board.Value.BoardId, "Auto Card", Column: "In Progress", LocalKey: "auto-1"), Token);
        Assert.True(card.IsSuccess, card.IsError ? card.Error.ToString() : null);
        Assert.Equal((board.Value.BoardId, "In Progress", true), (card.Value.BoardId, card.Value.Column, card.Value.Changed));

        // Mark card hands-off; workflow upsert must fail with SND-BOARD-003 and leave title unchanged
        using (h.Boards.Human())
        {
            _ = (await h.Cards().SetHandsOff(new BoardCardFlagging(card.Value.CardId, HandsOff: true), Token)).Value;
        }

        await h.Boards.CatchUp();
        var blocked = await writer.UpsertCard(new BoardCardToUpsert(board.Value.BoardId, "Overwrite Attempt", LocalKey: "auto-1"), Token);
        Assert.Equal(SindriErrors.CardHandsOff.Code, blocked.Error.Code);

        var createdEvent = Assert.Single(h.Boards.Slice.Store.Events, e => string.Equals(e.IdempotencyKey, "board.created:" + board.Value.BoardId.Value, StringComparison.Ordinal));
        var cardEvent = Assert.Single(h.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardAdded);
        Assert.DoesNotContain(h.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardUpdated);
        Assert.Equal("service:workflow", createdEvent.Envelope.Actor);
        Assert.Equal("service:workflow", cardEvent.Envelope.Actor);
    }

    [Fact]
    public void A_workflow_chaining_board_create_into_board_card_upsert_validates_cleanly()
    {
        var port = new FakeBoardWritePort();
        var blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal)
        {
            ["board_create"] = new BoardCreateBlock(port),
            ["board_card_upsert"] = new BoardCardUpsertBlock(port),
        };
        var spec = GraphFixtures.Spec(
            [
                GraphFixtures.Trigger("start"),
                new(NodeId.From("make_board"), "board_create", Title: null, new JsonObject { ["name"] = "Sprint" }),
                new(NodeId.From("add_card"), "board_card_upsert", Title: null, new JsonObject { ["board"] = "{{make_board.boardId}}", ["title"] = "First task", ["localKey"] = "t1" }),
            ],
            [GraphFixtures.Edge("start", "make_board"), GraphFixtures.Edge("make_board", "add_card")]);

        var validated = GraphFixtures.Validator(blocks: blocks).Validate(spec, GraphMode.Activate);

        Assert.True(validated.Passed, string.Join("; ", validated.Findings));
    }

    /// <summary>Runs <see cref="BoardWritePortContract"/> against <see cref="FakeBoardWritePort"/>.</summary>
    [Lane(TestLane.Unit)]
    public sealed class FakeBoardWritePortContractTests : BoardWritePortContract
    {
        protected override ValueTask<(IBoardWritePort Port, Func<BoardCardId, ValueTask> MarkHandsOff)> Create()
        {
            var fake = new FakeBoardWritePort();
            return ValueTask.FromResult<(IBoardWritePort, Func<BoardCardId, ValueTask>)>((fake, card =>
            {
                fake.SetHandsOff(card, handsOff: true);
                return ValueTask.CompletedTask;
            }));
        }
    }

    /// <summary>Runs <see cref="BoardWritePortContract"/> against the real <see cref="WorkflowBoardWriter"/>.</summary>
    [Lane(TestLane.Unit)]
    public sealed class WorkflowBoardWriterContractTests : BoardWritePortContract
    {
        protected override async ValueTask<(IBoardWritePort Port, Func<BoardCardId, ValueTask> MarkHandsOff)> Create()
        {
            var h = await BoardCardsHarness.Start();
            var gate = new CardAutomationGate(h.Boards.Views.Reader, h.Boards.Slice.Store, h.Boards.Views.Progress);
            var inner = Writer(h, gate);
            var catchingUp = new CatchingUpPort(inner, h);
            return (catchingUp, async card =>
            {
                using (h.Boards.Human())
                {
                    _ = (await h.Cards(gate).SetHandsOff(new BoardCardFlagging(card, HandsOff: true), TestContext.Current.CancellationToken)).Value;
                }

                await h.Boards.CatchUp();
            });
        }

        // why: BoardCardsHarness uses a manual projector, so contract calls catch up views between sequential calls as the live projector does
        private sealed class CatchingUpPort(IBoardWritePort inner, BoardCardsHarness harness) : IBoardWritePort
        {
            public async ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken)
            {
                var result = await inner.CreateBoard(board, cancellationToken);
                await harness.Boards.CatchUp();
                return result;
            }

            public async ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken)
            {
                var result = await inner.UpsertCard(card, cancellationToken);
                await harness.Boards.CatchUp();
                return result;
            }
        }
    }
}
