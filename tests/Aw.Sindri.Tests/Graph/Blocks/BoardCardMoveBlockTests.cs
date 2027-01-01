using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'board_card_move' block over the board write port, live and in a test run.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardMoveBlockTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly FakeBoardWritePort _port = new();

    [Fact]
    public async Task Moves_the_card_and_says_where_it_is()
    {
        var card = await Card();

        var moved = await new BoardCardMoveBlock(_port).Execute(Move(card, " In Progress "), Token);

        Assert.True(moved.IsSuccess, moved.IsError ? moved.Error.ToString() : null);
        Assert.True(JsonNode.DeepEquals(
            new JsonObject { ["cardId"] = card.Value, ["column"] = "In Progress", ["version"] = 2, ["changed"] = true },
            new JsonObject(moved.Value.Outputs.Select(static o => KeyValuePair.Create(o.Key, o.Value?.DeepClone())))));
        Assert.Equal(new BoardCardToMove(card, "In Progress"), Assert.Single(_port.Moves));
    }

    [Fact]
    public async Task A_test_run_records_the_move_and_moves_nothing()
    {
        var card = await Card();
        var sink = GraphTestRecorder.Begin();
        try
        {
            var dry = await new BoardCardMoveBlock(GraphFence.BoardWrites(_port)).Execute(Move(card, "In Progress"), Token);
            Assert.True(dry.IsSuccess, dry.IsError ? dry.Error.ToString() : null);
        }
        finally
        {
            GraphTestRecorder.End();
        }

        Assert.Empty(_port.Moves);
        Assert.Equal($"would have: move '{card.Value}' to 'In Progress'", Assert.Single(sink));
    }

    [Fact]
    public async Task A_blank_or_invalid_config_stops_the_step_and_the_save()
    {
        var block = new BoardCardMoveBlock(_port);

        var noCard = await block.Execute(BlockFakes.Context(new JsonObject { ["cardId"] = null, ["column"] = "Build" }), Token);
        var noColumn = await block.Execute(BlockFakes.Context(new JsonObject { ["cardId"] = "crd_0000000000000001", ["column"] = " " }), Token);

        Assert.All([noCard, noColumn], static r => Assert.Equal(SindriErrors.GraphBlockFailed.Code, r.Error.Code));
        Assert.Empty(block.CheckConfig(new JsonObject { ["cardId"] = "{{backlog.firstCardId}}", ["column"] = "Build" }));
        Assert.Equal(["cardId", "column"], block.CheckConfig(new JsonObject { ["cardId"] = "../invalid" }).Select(static p => p.Field), StringComparer.Ordinal);
    }

    private async Task<BoardCardId> Card()
    {
        var board = (await _port.CreateBoard(new BoardToCreate("Work"), Token)).Value.BoardId;
        return (await _port.UpsertCard(new BoardCardToUpsert(board, "Task", Column: "To Do", LocalKey: "k1"), Token)).Value.CardId;
    }

    private static BlockContext Move(BoardCardId card, string column) => BlockFakes.Context(new JsonObject { ["cardId"] = card.Value, ["column"] = column });
}
