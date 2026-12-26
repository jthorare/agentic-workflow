using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>Issue 6774, F7: a 'prompt' step with 'noTools' asks only for a model without tools.</summary>
[Lane(TestLane.Unit)]
public sealed class PromptNoToolsTests
{
    private static async Task<Result<BlockResult>> Run(IGraphModelPort port, bool noTools)
    {
        var config = new JsonObject { ["prompt"] = "Say hi", ["noTools"] = noTools };
        return await new PromptBlock(port).Execute(BlockFakes.Context(config), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_port_that_cannot_promise_it_is_not_asked_with_tools_instead()
    {
        var port = new BlockFakes.ScriptedModelPort("{}");

        var done = await Run(port, noTools: true);

        Assert.True(done.IsError);
        Assert.Empty(port.Prompts);
    }

    [Fact]
    public async Task The_fence_of_a_test_run_keeps_the_call_tool_free()
    {
        var port = new ToolFree();

        var done = await Run(GraphFence.Model(port), noTools: true);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
        Assert.Equal(1, port.Asked);
    }

    private sealed class ToolFree : IGraphModelPort
    {
        public int Asked { get; private set; }

        public string Untrusted(string source, string text) => text;

        public ValueTask<Result<string>> Ask(string prompt, CancellationToken cancellationToken) => throw new InvalidOperationException("asked with tools");

        public ValueTask<Result<ModelAnswer>> AnswerWithoutTools(string prompt, CancellationToken cancellationToken)
        {
            Asked++;
            return ValueTask.FromResult<Result<ModelAnswer>>(new ModelAnswer("{}"));
        }
    }
}
