using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Tests.Graph.Blocks;

[Lane(TestLane.Unit)]
public sealed class RunOutcomeBlockTests
{
    [Theory]
    [InlineData("human:cli", "person")]
    [InlineData("person", "person")]
    [InlineData("session:launch:abc", "session")]
    [InlineData("session", "session")]
    [InlineData("timeout", "workflow")]
    [InlineData("Ada", "workflow")]
    [InlineData(null, "workflow")]
    public async Task The_block_hands_on_its_outcome_and_never_a_name(string? actor, string by)
    {
        var config = new JsonObject { ["kind"] = "stopped", ["text"] = "Nothing was built.", ["by"] = actor };

        var result = (await new RunOutcomeBlock().Execute(BlockFakes.Context(config), TestContext.Current.CancellationToken)).Value;

        Assert.Equal(("stopped", "Nothing was built.", by), (result.Outputs["kind"]!.GetValue<string>(), result.Outputs["text"]!.GetValue<string>(), result.Outputs["by"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData("done", true)]
    [InlineData("stopped", true)]
    [InlineData("nothing", true)]
    [InlineData("needs_skill", true)]
    [InlineData("failed", false)]
    [InlineData("{{work.summary}}", false)]
    public void An_unknown_kind_is_refused_when_the_workflow_is_saved(string kind, bool accepted)
    {
        var problems = new RunOutcomeBlock().CheckConfig(new JsonObject { ["kind"] = kind, ["text"] = "x" });

        Assert.Equal(accepted, problems.Count == 0);
    }

    [Theory]
    [InlineData("failed", "x")]
    [InlineData("done", " ")]
    public async Task A_kind_it_does_not_know_or_an_empty_text_fails_the_node(string kind, string text)
    {
        var result = await new RunOutcomeBlock().Execute(BlockFakes.Context(new JsonObject { ["kind"] = kind, ["text"] = text }), TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
    }
}
