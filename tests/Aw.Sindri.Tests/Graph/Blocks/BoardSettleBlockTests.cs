using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Host;
using Aw.Sindri.Testing.Boards;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'board_settle' node (boards spec REQ-10): what it hands its port, what later steps read, and that a test run reaches no card and no worktree.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardSettleBlockTests
{
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");

    private readonly FakeBoardSettlePort _port = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Config(string card = "crd-1") => new() { ["cardId"] = card };

    [Fact]
    public async Task Settles_the_card_for_its_own_run_and_says_what_it_did()
    {
        _port.Put(_card, new BoardSettleCase());
        var context = BlockFakes.Context(Config());

        var done = await new BoardSettleBlock(_port).Execute(context, Token);

        Assert.Equal((context.RunId, _card), Assert.Single(_port.Asked));
        var outputs = new JsonObject(done.Value.Outputs.Select(static o => KeyValuePair.Create(o.Key, o.Value?.DeepClone())));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"cardId":"crd-1","column":"Done","removedWorktrees":["wt_000000000001"],"keptWorktrees":[],"changed":true,"note":""}"""), outputs), outputs.ToJsonString());
    }

    [Fact]
    public async Task A_tree_that_stays_is_in_the_outputs_with_its_reason()
    {
        _port.Put(_card, new BoardSettleCase(Dirty: true));

        var done = await new BoardSettleBlock(_port).Execute(BlockFakes.Context(Config()), Token);

        Assert.Equal("""["/trees/api has changes and was left as it is"]""", done.Value.Outputs["keptWorktrees"]?.ToJsonString());
    }

    [Fact]
    public async Task A_refusal_fails_the_node_with_its_code()
    {
        _port.Put(_card, new BoardSettleCase(HandsOff: true));

        var failed = await new BoardSettleBlock(_port).Execute(BlockFakes.Context(Config()), Token);

        Assert.Equal(SindriErrors.CardHandsOff.Code, failed.Error.Code);
    }

    [Fact]
    public async Task A_value_that_is_no_card_id_never_reaches_the_port()
    {
        var failed = await new BoardSettleBlock(_port).Execute(BlockFakes.Context(Config(string.Empty)), Token);

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, failed.Error.Code);
        Assert.Empty(_port.Asked);
    }

    [Fact]
    public void The_config_takes_a_card_id_a_pr_or_a_reference()
    {
        var block = new BoardSettleBlock(_port);

        Assert.Empty(block.CheckConfig(Config()));
        Assert.Empty(block.CheckConfig(Config("acme/api#42")));
        Assert.Empty(block.CheckConfig(Config("{{start.payload.cardId}}")));
        _ = Assert.Single(block.CheckConfig([]));
    }

    [Fact]
    public async Task Settles_by_pr_reference_and_returns_clean_no_op_when_no_card_holds_the_pr()
    {
        _port.Put(_card, new BoardSettleCase(), "acme/api#42");
        var block = new BoardSettleBlock(_port);

        var matched = await block.Execute(BlockFakes.Context(Config("Acme/Api#42")), Token);
        var unmatched = await block.Execute(BlockFakes.Context(Config("acme/api#999")), Token);

        Assert.True(matched.IsSuccess);
        var matchedOutputs = new JsonObject(matched.Value.Outputs.Select(static o => KeyValuePair.Create(o.Key, o.Value?.DeepClone())));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"cardId":"crd-1","column":"Done","removedWorktrees":["wt_000000000001"],"keptWorktrees":[],"changed":true,"note":""}"""), matchedOutputs), matchedOutputs.ToJsonString());

        Assert.True(unmatched.IsSuccess);
        var unmatchedOutputs = new JsonObject(unmatched.Value.Outputs.Select(static o => KeyValuePair.Create(o.Key, o.Value?.DeepClone())));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"cardId":"","column":"","removedWorktrees":[],"keptWorktrees":[],"changed":false,"note":""}"""), unmatchedOutputs), unmatchedOutputs.ToJsonString());
        Assert.Equal(["acme/api#42", "acme/api#999"], _port.AskedByPr.Select(static c => c.Pr), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_test_run_records_the_settle_and_calls_nothing()
    {
        _port.Put(_card, new BoardSettleCase());
        var block = new BoardSettleBlock(GraphFence.BoardSettle(_port));
        var lines = GraphTestRecorder.Begin();
        try
        {
            var done = await block.Execute(BlockFakes.Context(Config()), Token);

            Assert.True(done.IsSuccess);
            Assert.Contains("would have: settle card 'crd-1'", Assert.Single(lines), StringComparison.Ordinal);
            Assert.Empty(_port.Asked);
        }
        finally
        {
            GraphTestRecorder.End();
        }
    }

    [Fact]
    public async Task Outside_a_test_run_the_fence_passes_the_call_on()
    {
        _port.Put(_card, new BoardSettleCase());

        var done = await GraphFence.BoardSettle(_port).Settle(BlockFakes.Context(Config()).RunId, _card, Token);

        Assert.True(done.Value.Changed);
        _ = Assert.Single(_port.Asked);
    }

    [Fact]
    public async Task A_note_clears_cardId_and_forwards_the_note()
    {
        _port.Put(_card, new BoardSettleCase(Note: "Auto-move is off"));

        var done = await new BoardSettleBlock(_port).Execute(BlockFakes.Context(Config()), Token);

        Assert.True(done.IsSuccess);
        Assert.Equal(string.Empty, done.Value.Outputs["cardId"]?.GetValue<string>());
        Assert.Equal("Auto-move is off", done.Value.Outputs["note"]?.GetValue<string>());
    }

    [Fact]
    public async Task FencedRegistry_in_host_composition_fences_board_settle_during_test_runs()
    {
        var spy = new FakeBoardSettlePort();
        spy.Put(_card, new BoardSettleCase());
        var services = Composition.Compose(new ServiceCollection(), static _ => null, new FakeTimeProvider());
        _ = services.Replace(ServiceDescriptor.Singleton<IBoardSettlePort>(spy));
        await using var provider = services.BuildServiceProvider();
        var block = Assert.IsType<BoardSettleBlock>(provider.GetRequiredService<GraphBlockRegistry>().Find(BoardSettleBlock.TypeName));

        var lines = GraphTestRecorder.Begin();
        try
        {
            var result = await block.Execute(BlockFakes.Context(Config()), Token);

            Assert.True(result.IsSuccess);
            Assert.Contains("would have: settle card 'crd-1'", Assert.Single(lines), StringComparison.Ordinal);
            Assert.Empty(spy.Asked);
        }
        finally
        {
            GraphTestRecorder.End();
        }
    }
}
