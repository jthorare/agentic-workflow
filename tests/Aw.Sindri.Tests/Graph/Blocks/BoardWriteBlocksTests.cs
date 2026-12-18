using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.Boards;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>
/// The 'board_create' and 'board_card_upsert' workflow blocks (boards Ph3d): config validation, execution outputs, test-mode fencing through
/// <see cref="GraphFence.BoardWrites"/>, and live writes through <see cref="WorkflowBoardWriter"/> attributed to 'service:workflow'.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardWriteBlocksTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal sealed class RecordingBoardWritePort : IBoardWritePort
    {
        public List<BoardToCreate> Boards { get; } = [];

        public List<BoardCardToUpsert> Cards { get; } = [];

        public Error? Fail { get; set; }

        public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken)
        {
            if (Fail is not null)
            {
                return ValueTask.FromResult(Results.Failure<BoardMade>(Fail));
            }

            Boards.Add(board);
            var id = BoardId.From(string.Create(CultureInfo.InvariantCulture, $"brd_{Boards.Count:D16}"));
            return ValueTask.FromResult(Results.Success(new BoardMade(id, board.Name, board.Repo)));
        }

        public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken)
        {
            if (Fail is not null)
            {
                return ValueTask.FromResult(Results.Failure<BoardCardMade>(Fail));
            }

            Cards.Add(card);
            var id = BoardCardId.From(string.Create(CultureInfo.InvariantCulture, $"crd_{Cards.Count:D16}"));
            return ValueTask.FromResult(Results.Success(new BoardCardMade(id, card.Board, card.Column ?? "To Do", Version: 1, Changed: true)));
        }
    }

    [Fact]
    public async Task Board_create_creates_a_board_and_exposes_board_id_name_and_repo()
    {
        var port = new RecordingBoardWritePort();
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
    public async Task Board_card_upsert_writes_through_the_port_and_validates_config()
    {
        var port = new RecordingBoardWritePort();
        var block = new BoardCardUpsertBlock(port);

        var ok = await block.Execute(BlockFakes.Context(new JsonObject
        {
            ["board"] = "brd_0000000000000001",
            ["title"] = "  Ship it ",
            ["column"] = "In Progress",
            ["localKey"] = "ship-1",
            ["issueKey"] = "AW-4912",
        }), Token);

        Assert.True(ok.IsSuccess, ok.IsError ? ok.Error.ToString() : null);
        Assert.Equal("crd_0000000000000001", ok.Value.Outputs["cardId"]!.GetValue<string>());
        Assert.Equal("brd_0000000000000001", ok.Value.Outputs["boardId"]!.GetValue<string>());
        Assert.Equal("In Progress", ok.Value.Outputs["column"]!.GetValue<string>());
        Assert.Equal(1L, ok.Value.Outputs["version"]!.GetValue<long>());
        Assert.True(ok.Value.Outputs["changed"]!.GetValue<bool>());

        var bothIds = block.CheckConfig(new JsonObject { ["board"] = "brd_0000000000000001", ["title"] = "x", ["linearIssue"] = "abc", ["localKey"] = "k" });
        var badBoard = block.CheckConfig(new JsonObject { ["board"] = "not a board", ["title"] = "x" });
        var refBoard = block.CheckConfig(new JsonObject { ["board"] = "{{make_board.boardId}}", ["title"] = "x" });
        Assert.Contains(bothIds, static p => p.Field == "localKey");
        Assert.Contains(badBoard, static p => p.Field == "board");
        Assert.Empty(refBoard);
    }

    [Fact]
    public async Task Graph_fence_records_would_have_and_never_calls_the_real_port_in_test_mode()
    {
        var real = new RecordingBoardWritePort();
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
    public async Task Workflow_board_writer_writes_real_boards_and_cards_as_service_workflow()
    {
        var h = await BoardCardsHarness.Start();
        var writer = new WorkflowBoardWriter(h.Boards.Create(), new UpsertBoardCardService(h.Cards(), h.Boards.Slice.Callers), h.Boards.Slice.Callers);

        var board = await writer.CreateBoard(new BoardToCreate(WorkflowRunId.From("wf@1:1"), "Workflow Board", "web"), Token);
        Assert.True(board.IsSuccess, board.IsError ? board.Error.ToString() : null);
        await h.Boards.CatchUp();

        var card = await writer.UpsertCard(new BoardCardToUpsert(WorkflowRunId.From("wf@1:1"), board.Value.BoardId, "Auto Card", Column: "In Progress", LinearIssue: null, IssueKey: null, Workspace: null, LocalKey: "auto-1"), Token);
        Assert.True(card.IsSuccess, card.IsError ? card.Error.ToString() : null);
        Assert.Equal((board.Value.BoardId, "In Progress", true), (card.Value.BoardId, card.Value.Column, card.Value.Changed));

        var createdEvent = Assert.Single(h.Boards.Slice.Store.Events, e => string.Equals(e.IdempotencyKey, "board.created:" + board.Value.BoardId.Value, StringComparison.Ordinal));
        var cardEvent = Assert.Single(h.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardAdded);
        Assert.Equal("service:workflow", createdEvent.Envelope.Actor);
        Assert.Equal("service:workflow", cardEvent.Envelope.Actor);
    }

    [Fact]
    public void A_workflow_chaining_board_create_into_board_card_upsert_validates_cleanly()
    {
        var port = new RecordingBoardWritePort();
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
}
