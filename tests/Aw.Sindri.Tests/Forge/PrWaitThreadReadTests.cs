using System.Text.Json.Nodes;
using Aw.Forge.Core;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Features.WaitForPullRequest;
using Aw.Sindri.Tests.Graph.Blocks;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Forge;

/// <summary>What 'pr_wait' answers about review threads, over the real port adapter: the block and the MCP tool say the same, whichever call reads the threads (issue 5604).</summary>
[Lane(TestLane.Integration)]
public sealed class PrWaitThreadReadTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Result<WaitForPullRequestResponse>> Tool(OnePullForge world, string until) =>
        await new WaitForPullRequestService(world.Pulls, new FakeTimeProvider()).Handle(new WaitForPullRequestRequest("acme/api#1", until, TimeoutSeconds: 4, IntervalSeconds: 5), Token);

    private static async Task<Result<BlockResult>> Block(OnePullForge world, string until) =>
        await new PrWaitBlock(world.Pulls).Execute(BlockFakes.Context(new JsonObject { ["pr"] = "acme/api#1", ["until"] = until }), Token);

    [Fact]
    public async Task An_open_thread_asks_for_attention_and_a_top_level_comment_is_not_counted()
    {
        using var world = await OnePullForge.Open(Token);
        world.Comment();

        var tool = (await Tool(world, "attention")).Value;
        var block = (await Block(world, "attention")).Value.Outputs;

        Assert.Equal((true, "open_threads", 1), (tool.Met, tool.Reason, tool.UnresolvedThreads));
        Assert.Equal((true, "open_threads", 1), (block["met"]!.GetValue<bool>(), block["reason"]!.GetValue<string>(), block["unresolvedThreads"]!.GetValue<int>()));
    }

    [Fact]
    public async Task With_no_thread_nothing_asks_for_attention()
    {
        using var world = await OnePullForge.Open(Token);

        var tool = (await Tool(world, "attention")).Value;
        var block = (await Block(world, "attention")).Value.Outputs;

        Assert.Equal((false, true, string.Empty, 0), (tool.Met, tool.TimedOut, tool.Reason, tool.UnresolvedThreads));
        Assert.Equal((false, string.Empty, 0), (block["met"]!.GetValue<bool>(), block["reason"]!.GetValue<string>(), block["unresolvedThreads"]!.GetValue<int>()));
    }

    // why: the answer always carries the count, so even a wait that doesn't depend on threads must refuse when it can't be read
    [Theory]
    [InlineData("attention")]
    [InlineData("checks_pass")]
    public async Task A_thread_read_that_fails_is_the_answer_never_a_count_of_zero(string until)
    {
        using var world = await OnePullForge.Open(Token);
        world.Forge.ThreadsFailure = ForgeErrors.Rejected.With("more than 3000 comments");

        var tool = (await Tool(world, until)).Error;
        var block = (await Block(world, until)).Error;

        Assert.Equal((SindriErrors.ForgeRefused.Code, "AW-FORGE-007: more than 3000 comments"), (tool.Code, tool.Message));
        Assert.Equal((tool.Code, tool.Message), (block.Code, block.Message));
    }

    [Fact]
    public async Task A_head_that_moves_before_the_thread_read_leaves_the_answer_on_the_head_that_was_read()
    {
        using var world = await OnePullForge.Open(Token);
        world.Comment();
        world.Forge.BeforeThreads = world.MoveHead;

        var tool = (await Tool(world, "checks_pass")).Value;

        Assert.Equal((true, "checks_passed", "passing", OnePullForge.Head, 1), (tool.Met, tool.Reason, tool.Checks, tool.HeadSha, tool.UnresolvedThreads));
    }

    [Fact]
    public async Task The_block_keeps_the_head_that_was_read_too()
    {
        using var world = await OnePullForge.Open(Token);
        world.Forge.BeforeThreads = world.MoveHead;

        var block = (await Block(world, "checks_pass")).Value.Outputs;

        Assert.Equal((true, OnePullForge.Head), (block["met"]!.GetValue<bool>(), block["headSha"]!.GetValue<string>()));
    }

    [Fact]
    public async Task One_wait_reads_the_thread_list_once()
    {
        using var world = await OnePullForge.Open(Token);

        _ = (await Tool(world, "checks_pass")).Value;
        Assert.Equal(1, world.Forge.ThreadReads);

        _ = (await Block(world, "checks_pass")).Value;
        Assert.Equal(2, world.Forge.ThreadReads);
    }
}
