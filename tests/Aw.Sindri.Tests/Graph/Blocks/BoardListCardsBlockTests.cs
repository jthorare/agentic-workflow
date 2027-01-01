using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'board_list_cards' block over the projected cards: what a schedule reads to see how many cards are busy and which one is next.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardListCardsBlockTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly ViewsHarness _h = new();

    [Fact]
    public async Task Counts_the_busy_cards_and_names_the_card_that_waited_longest()
    {
        await Board();
        await Add("crd-z", "Backlog", "Oldest", "ENG-1", "owner/app#42");
        await Add("crd-b", "Fix", "Busy one");
        await Add("crd-c", "Review", "Busy two");
        await Add("crd-a", "Backlog", "Newest");

        var busy = await List(new JsonObject { ["columns"] = new JsonArray("fix", "Review") });
        var waiting = await List(new JsonObject { ["column"] = "Backlog" });
        var all = await List([]);

        Assert.Equal(2, Count(busy));
        Assert.Equal(["crd-b", "crd-c"], Ids(busy), StringComparer.Ordinal);
        Assert.Equal(2, Count(waiting));
        Assert.Equal("crd-z", First(waiting));
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{"id":"crd-z","title":"Oldest","column":"Backlog","issueKey":"ENG-1","primaryPr":"owner/app#42"}"""),
            waiting.Value.Outputs["cards"]![0]));
        Assert.Equal(4, Count(all));
    }

    [Fact]
    public async Task An_empty_column_has_no_first_card()
    {
        await Board();

        var read = await List(new JsonObject { ["column"] = "Backlog" });

        Assert.Equal(0, Count(read));
        Assert.Empty(Ids(read));
        Assert.Null(First(read));
    }

    [Fact]
    public async Task The_first_card_is_one_that_a_workflow_may_move()
    {
        await Board();
        await Add("crd-a", "Backlog", "The owner's");
        await _h.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(BoardCardId.From("crd-a"), HandsOff: true, Version: 2));
        await Add("crd-b", "Backlog", "Free");

        var read = await List(new JsonObject { ["column"] = "Backlog" });

        Assert.Equal(2, Count(read));
        Assert.Equal("crd-b", First(read));
    }

    [Fact]
    public async Task A_card_off_the_board_or_on_another_board_is_not_listed()
    {
        await Board();
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(BoardId.From("brd-2"), "Other", ["Backlog"], Repo: null));
        await Add("crd-a", "Backlog", "Taken off");
        await _h.Fold(EventTypes.BoardCardArchiveSet, new BoardCardArchiveSet(BoardCardId.From("crd-a"), Archived: true, Version: 2));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd-b"), BoardId.From("brd-2"), "Backlog", "Elsewhere", IssueKey: null, PrimaryPr: null));

        Assert.Equal(0, Count(await List([])));
    }

    [Fact]
    public async Task A_long_column_lists_what_fits_in_a_step_and_still_counts_every_card()
    {
        await Board();
        for (var i = 0; i < 200; i++)
        {
            await Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"crd-{i:D3}"), "Backlog", new string('é', 300));
        }

        var read = await List(new JsonObject { ["column"] = "Backlog" });

        Assert.Equal(200, Count(read));
        Assert.Equal("crd-000", First(read));
        Assert.InRange(new JsonObject(read.Value.Outputs.Select(static o => KeyValuePair.Create(o.Key, o.Value?.DeepClone()))).ToJsonString().Length, 1, 64 * 1024);
    }

    [Fact]
    public async Task A_wrong_column_or_board_stops_the_step_instead_of_counting_nothing()
    {
        await Board();

        var column = await List(new JsonObject { ["columns"] = new JsonArray("Fix", "Biuld") });
        var notText = await List(new JsonObject { ["columns"] = new JsonArray(1) });
        var noColumns = await List(new JsonObject { ["columns"] = new JsonArray() });
        var board = await List(new JsonObject { ["board"] = "brd-9" });
        var invalid = await List(new JsonObject { ["board"] = "../invalid" });

        Assert.All([column, notText, noColumns, invalid], static r => Assert.Equal(SindriErrors.GraphBlockFailed.Code, r.Error.Code));
        Assert.Contains("Biuld", column.Error.Message, StringComparison.Ordinal);
        Assert.Equal(SindriErrors.BoardNotFound.Code, board.Error.Code);
    }

    [Fact]
    public void The_config_takes_one_column_or_a_list()
    {
        var block = Block();

        Assert.Empty(block.CheckConfig(new JsonObject { ["board"] = "{{trigger.payload.boardId}}" }));
        Assert.Equal("board", Assert.Single(block.CheckConfig(new JsonObject { ["board"] = "../invalid" })).Field);
        Assert.Equal("columns", Assert.Single(block.CheckConfig(new JsonObject { ["board"] = "brd-1", ["column"] = "Fix", ["columns"] = new JsonArray("Fix") })).Field);
    }

    private BoardListCardsBlock Block() => new(_h.Views, _h.Slice.Store, _h.Progress);

    private Task Board() => _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Backlog", "Fix", "Review", "Done"], "owner/app"));

    // why: the clock moves so that each card has its own age
    private async Task Add(string id, string column, string title, string? issueKey = null, string? pr = null)
    {
        _h.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From(id), _board, column, title, issueKey, pr));
    }

    private async Task<Result<BlockResult>> List(JsonObject config)
    {
        config["board"] ??= _board.Value;
        return await Block().Execute(BlockFakes.Context(config), Token);
    }

    private static int Count(Result<BlockResult> read) => read.Value.Outputs["count"]!.GetValue<int>();

    private static string? First(Result<BlockResult> read) => read.Value.Outputs["firstCardId"]?.GetValue<string>();

    private static IEnumerable<string> Ids(Result<BlockResult> read) => read.Value.Outputs["cards"]!.AsArray().Select(static c => c!["id"]!.GetValue<string>());
}
