using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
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

    internal static WorkflowBoardWriter Writer(BoardCardsHarness h, ICardAutomationGate? gate = null, CommandGateLock? commandGate = null, IBoardBindingDispatcher? dispatcher = null, ICardRuns? runs = null)
    {
        var cardGate = gate ?? new CardAutomationGate(h.Boards.Views.Views, h.Boards.Slice.Store, h.Boards.Views.Progress);
        var creator = new WorkflowBoardCreator(h.Boards.Create(), h.Boards.Slice.Callers, new CommandGateAccess(commandGate ?? new CommandGateLock(), h.Boards.Slice.Clock), h.Boards.Slice.Store, h.Boards.Views.Progress);
        var upserter = new WorkflowBoardCardUpserter(
            new UpsertBoardCardService(h.Cards(cardGate), h.Boards.Slice.Callers),
            h.Cards(cardGate),
            h.Boards.Slice.Callers,
            cardGate,
            h.Boards.Views.Views,
            h.Boards.Slice.Store,
            h.Boards.Views.Progress);
        var linker = new WorkflowBoardCardLinker(h.Cards(cardGate), h.Boards.Slice.Callers, cardGate,
            new OwnerWorkflowAuthority(new InMemoryWorkflowRunStore(h.Boards.Slice.Clock), new InMemoryWorkflowStore(h.Boards.Slice.Clock), h.Boards.Slice.Store, h.Boards.Slice.Events));
        return new WorkflowBoardWriter(creator, upserter, linker, new WorkflowBoardCardMover(h.Cards(cardGate), h.Boards.Slice.Callers, cardGate, h.Boards.Slice.Clock, dispatcher, runs));
    }

    [Fact]
    public async Task A_workflow_write_about_an_issue_respects_the_hands_off_card_made_from_its_key()
    {
        var h = await BoardCardsHarness.Start();
        using (h.Boards.Human())
        {
            var hand = (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.OfIssueKey("ENG-1"), "My plan", "ENG-1"), Token)).Value.Card;
            _ = (await h.Cards().SetHandsOff(new BoardCardFlagging(hand.Id, HandsOff: true), Token)).Value;
        }

        await h.Boards.CatchUp();
        var blocked = await Writer(h).UpsertCard(new BoardCardToUpsert(BoardCardsHarness.Work, "Build checkout", LinearIssue: BoardCardsHarness.Issue, IssueKey: "ENG-1"), Token);

        Assert.Equal(SindriErrors.CardHandsOff.Code, blocked.Error.Code);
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
        var invalidBoard = await cardBlock.Execute(BlockFakes.Context(new JsonObject { ["board"] = "not a board", ["title"] = "X" }), Token);
        var emptyTitle = await cardBlock.Execute(BlockFakes.Context(new JsonObject { ["board"] = "brd_0000000000000001", ["title"] = "   " }), Token);

        Assert.All([emptyName, missingBoard, invalidBoard, emptyTitle], static r => Assert.Equal(SindriErrors.GraphBlockFailed.Code, r.Error.Code));
        Assert.Empty(port.Boards);
        Assert.Empty(port.Cards);
    }

    [Fact]
    public async Task Board_card_upsert_writes_through_the_port()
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
    }

    [Fact]
    public async Task Board_card_upsert_links_its_evidence_once_and_answers_with_the_card_that_holds_it()
    {
        var port = new FakeBoardWritePort();
        var board = (await port.CreateBoard(new BoardToCreate("Work"), Token)).Value.BoardId;
        var block = new BoardCardUpsertBlock(port);
        JsonObject Config(string key) => new() { ["board"] = board.Value, ["title"] = "Idea", ["localKey"] = key, ["evidence"] = " /research/a.md " };

        var first = await block.Execute(BlockFakes.Context(Config("a")), Token);
        var repeat = await block.Execute(BlockFakes.Context(Config("b")), Token);

        Assert.True(first.IsSuccess, first.IsError ? first.Error.ToString() : null);
        Assert.True(repeat.IsSuccess, repeat.IsError ? repeat.Error.ToString() : null);
        Assert.Equal("/research/a.md", Assert.Single(port.Links).Reference);
        Assert.Equal(first.Value.Outputs["cardId"]!.GetValue<string>(), repeat.Value.Outputs["cardId"]!.GetValue<string>());
        Assert.False(repeat.Value.Outputs["changed"]!.GetValue<bool>());
        _ = Assert.Single(port.Cards);
    }

    [Fact]
    public void Board_card_upsert_evidence_needs_a_key_and_evidence_that_vouches_for_a_commit_is_the_owners()
    {
        var block = new BoardCardUpsertBlock(new FakeBoardWritePort());
        var config = new JsonObject { ["board"] = "brd_0000000000000001", ["title"] = "Idea", ["evidence"] = "/research/a.md" };

        Assert.Equal("evidence", Assert.Single(block.CheckConfig(config)).Field);
        config["localKey"] = "a";
        Assert.Empty(block.CheckConfig(config));

        const string Spec = """{"version":1,"name":"Mark","nodes":[{"id":"start","type":"manual","config":{}},{"id":"mark","type":"board_card_upsert","config":{"board":"brd_0000000000000001","title":"x","localKey":"a","evidence":"proof-passed:abc"}}],"edges":[{"from":"start","to":"mark"}]}""";
        Assert.Equal("mark", OwnerOnlySteps.Find(GraphJson.Parse(Spec).Value));
    }

    [Fact]
    public async Task Board_card_upsert_hands_on_the_notes_and_cuts_them_at_the_cards_limit()
    {
        var port = new FakeBoardWritePort();
        var board = (await port.CreateBoard(new BoardToCreate("Work"), Token)).Value.BoardId;
        var block = new BoardCardUpsertBlock(port);

        foreach (var notes in new[] { " Ledger scan is slow ", new string('x', 9_000), "  " })
        {
            var config = new JsonObject { ["board"] = board.Value, ["title"] = "Slow", ["localKey"] = "slow-1", ["notes"] = notes };
            var ok = await block.Execute(BlockFakes.Context(config), Token);
            Assert.True(ok.IsSuccess, ok.IsError ? ok.Error.ToString() : null);
        }

        Assert.Equal("Ledger scan is slow", port.Cards[0].Notes);
        Assert.Equal(8_000, port.Cards[1].Notes!.Length);
        Assert.EndsWith("\n(cut)", port.Cards[1].Notes, StringComparison.Ordinal);
        Assert.Null(port.Cards[2].Notes);
    }

    [Fact]
    public async Task A_workflow_upsert_stores_its_notes_on_the_card_as_service_workflow()
    {
        var h = await BoardCardsHarness.Start();
        var writer = Writer(h);

        var slow = new BoardCardToUpsert(BoardCardsHarness.Work, "Slow", LocalKey: "slow-1", Notes: "Ledger scan is slow");
        var card = (await writer.UpsertCard(slow, Token)).Value;
        await h.Boards.CatchUp();

        Assert.Equal("Ledger scan is slow", (await h.Cards().Get(card.CardId, Token)).Value!.Card.Notes);
        var noted = Assert.Single(h.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardDetailsSet);
        Assert.Equal("service:workflow", noted.Envelope.Actor);
    }

    [Fact]
    public void Graph_validator_rejects_invalid_board_create_and_board_card_upsert_configs()
    {
        var port = new FakeBoardWritePort();
        var blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal)
        {
            ["board_create"] = new BoardCreateBlock(port),
            ["board_card_upsert"] = new BoardCardUpsertBlock(port),
        };
        var validator = GraphFixtures.Validator(blocks: blocks);

        var badBoardSpec = GraphFixtures.Spec(
            [GraphFixtures.Trigger("start"), new(NodeId.From("add"), "board_card_upsert", Title: null, new JsonObject { ["board"] = "not a board", ["title"] = "x" })],
            [GraphFixtures.Edge("start", "add")]);
        var bothKeysSpec = GraphFixtures.Spec(
            [GraphFixtures.Trigger("start"), new(NodeId.From("add"), "board_card_upsert", Title: null, new JsonObject { ["board"] = "brd_0000000000000001", ["title"] = "x", ["linearIssue"] = "abc", ["localKey"] = "k" })],
            [GraphFixtures.Edge("start", "add")]);
        var missingNameSpec = GraphFixtures.Spec(
            [GraphFixtures.Trigger("start"), new(NodeId.From("mk"), "board_create", Title: null, [])],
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
    public async Task Board_create_block_makes_a_board_with_its_columns_and_refuses_what_is_no_list()
    {
        var h = await BoardCardsHarness.Start();
        var block = new BoardCreateBlock(Writer(h));

        var made = await block.Execute(BlockFakes.Context(new JsonObject { ["name"] = "Fix bugs", ["columns"] = new JsonArray("Backlog", " Fix", "Done") }), Token);
        await h.Boards.CatchUp();
        var text = await block.Execute(BlockFakes.Context(new JsonObject { ["name"] = "Text", ["columns"] = "Backlog, Done" }), Token);
        var number = await block.Execute(BlockFakes.Context(new JsonObject { ["name"] = "Number", ["columns"] = new JsonArray("Backlog", 2) }), Token);
        var one = await block.Execute(BlockFakes.Context(new JsonObject { ["name"] = "One", ["columns"] = new JsonArray("Backlog") }), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.ToString() : null);
        Assert.Equal(["Backlog", "Fix", "Done"], h.Boards.Created()[^1].Columns, StringComparer.Ordinal);
        Assert.All([text, number, one], static r => Assert.True(r.IsError));
        Assert.Equal((SindriErrors.GraphBlockFailed.Code, SindriErrors.GraphBlockFailed.Code, SindriErrors.InvalidInput.Code), (text.Error.Code, number.Error.Code, one.Error.Code));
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

    [Fact]
    public async Task Board_create_block_enforces_command_gate_and_views_ready_guards_through_execute()
    {
        var h = await BoardCardsHarness.Start();
        var eventsBefore = h.Boards.Slice.Store.Events.Count;
        using var gateLock = new CommandGateLock();
        var port = GraphFence.BoardWrites(Writer(h, commandGate: gateLock));
        var createBlock = new BoardCreateBlock(port);

        // 1. Held command gate fails with WorkflowWriteErrors.Busy (SND-API-009) without writing a board
        Assert.True(await gateLock.Enter(h.Boards.Slice.Clock, Token));
        try
        {
            var busyTask = createBlock.Execute(BlockFakes.Context(new JsonObject { ["name"] = "Blocked By Gate" }), Token).AsTask();
            h.Boards.Slice.Clock.Advance(CommandGateLock.Limit + TimeSpan.FromSeconds(1));
            var busy = await busyTask;
            Assert.Equal(WorkflowWriteErrors.Busy.Code, busy.Error.Code);
        }
        finally
        {
            gateLock.Exit();
        }

        // 2. Rebuilding views fail immediately with SND-API-010 without writing a board
        h.Boards.Views.Progress.RequestRebuild();
        var rebuilding = await createBlock.Execute(BlockFakes.Context(new JsonObject { ["name"] = "Blocked By Rebuild" }), Token);
        Assert.Equal(SindriErrors.ViewsRebuilding.Code, rebuilding.Error.Code);
        Assert.Equal(eventsBefore, h.Boards.Slice.Store.Events.Count);
    }

    [Fact]
    public async Task Board_card_upsert_block_enforces_hands_off_and_views_ready_guards_through_execute()
    {
        var h = await BoardCardsHarness.Start();
        var port = GraphFence.BoardWrites(Writer(h));
        var createBlock = new BoardCreateBlock(port);
        var cardBlock = new BoardCardUpsertBlock(port);

        var createdBoard = await createBlock.Execute(BlockFakes.Context(new JsonObject { ["name"] = "Block Guard Board" }), Token);
        Assert.True(createdBoard.IsSuccess, createdBoard.IsError ? createdBoard.Error.ToString() : null);
        var boardId = createdBoard.Value.Outputs["boardId"]!.GetValue<string>();
        await h.Boards.CatchUp();

        var createdCard = await cardBlock.Execute(BlockFakes.Context(new JsonObject { ["board"] = boardId, ["title"] = "Original", ["localKey"] = "guard-1" }), Token);
        Assert.True(createdCard.IsSuccess, createdCard.IsError ? createdCard.Error.ToString() : null);
        var cardId = BoardCardId.From(createdCard.Value.Outputs["cardId"]!.GetValue<string>());
        await h.Boards.CatchUp();

        using (h.Boards.Human())
        {
            _ = (await h.Cards().SetHandsOff(new BoardCardFlagging(cardId, HandsOff: true), Token)).Value;
        }

        await h.Boards.CatchUp();
        var handsOffBlocked = await cardBlock.Execute(BlockFakes.Context(new JsonObject { ["board"] = boardId, ["title"] = "Should Refuse", ["localKey"] = "guard-1" }), Token);
        Assert.Equal(SindriErrors.CardHandsOff.Code, handsOffBlocked.Error.Code);
        Assert.DoesNotContain(h.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardUpdated);

        // Rebuilding views fail immediately with SND-API-010 via CardAutomationGate.Fresh
        h.Boards.Views.Progress.RequestRebuild();
        var rebuildBlocked = await cardBlock.Execute(BlockFakes.Context(new JsonObject { ["board"] = boardId, ["title"] = "Rebuild Refuse", ["localKey"] = "guard-1" }), Token);
        Assert.Equal(SindriErrors.ViewsRebuilding.Code, rebuildBlocked.Error.Code);
        Assert.DoesNotContain(h.Boards.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.BoardCardUpdated);
    }

    [Fact]
    public async Task Board_card_link_normalizes_github_pr_url_links_evidence_and_fences_in_test_mode()
    {
        var port = new FakeBoardWritePort();
        var board = (await port.CreateBoard(new BoardToCreate("Work"), Token)).Value.BoardId;
        var card = (await port.UpsertCard(new BoardCardToUpsert(board, "Task", LocalKey: "k1"), Token)).Value.CardId;
        var block = new BoardCardLinkBlock(port);

        var prLinked = await block.Execute(BlockFakes.Context(new JsonObject
        {
            ["cardId"] = card.Value,
            ["kind"] = "pr",
            ["reference"] = "https://github.com/jthorare/agentic-workflow/pull/5714",
            ["primary"] = true,
            ["from"] = "build",
        }), Token);

        Assert.True(prLinked.IsSuccess, prLinked.IsError ? prLinked.Error.ToString() : null);
        Assert.Equal("jthorare/agentic-workflow#5714", prLinked.Value.Outputs["primaryPr"]!.GetValue<string>());
        Assert.Equal("jthorare/agentic-workflow#5714", Assert.Single(port.Links).Reference);

        var fenced = GraphFence.BoardWrites(port);
        var sink = GraphTestRecorder.Begin();
        try
        {
            var dry = await new BoardCardLinkBlock(fenced).Execute(BlockFakes.Context(new JsonObject
            {
                ["cardId"] = card.Value,
                ["kind"] = "evidence",
                ["reference"] = "/tmp/tdd.html",
            }), Token);
            Assert.True(dry.IsSuccess, dry.IsError ? dry.Error.ToString() : null);
        }
        finally
        {
            GraphTestRecorder.End();
        }

        _ = Assert.Single(port.Links);
        Assert.Contains("would have: link evidence '/tmp/tdd.html'", Assert.Single(sink), StringComparison.Ordinal);
    }
}
