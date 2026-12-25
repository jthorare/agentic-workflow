using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A workflow has one trigger (#3075): picking a trigger block replaces it, so its outgoing edge stays.</summary>
[Lane(TestLane.Unit)]
public sealed class GraphEditReplaceTriggerTests
{
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this JSON
    private const string Blocks = """
        {"groups":[{"group":"Triggers","blocks":[
          {"type":"manual","title":"Manual","isTrigger":true,"config":[],"outputs":{},"branches":["out"],"exampleConfig":null,"exampleSpec":null},
          {"type":"schedule","title":"Schedule","isTrigger":true,"config":[],"outputs":{},"branches":["out"],"exampleConfig":null,"exampleSpec":null}]}]}
        """;
#pragma warning restore MA0136

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Picking_a_trigger_when_there_is_one_sends_replace_node_and_the_picker_says_so()
    {
        _f.Server.WorkflowBlocksAnswer = new RouteAnswer(HttpStatusCode.OK, Blocks);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.GraphEdit.BeginAdd(Token);
        Assert.True(page.GraphEdit.HasReplaceTrigger);

        await page.GraphEdit.AddStep(page.GraphEdit.Groups[0].Blocks[1], Token);
        Assert.Equal("This step has no settings. Save replaces the old trigger with it.", page.NoFieldsText);
        await page.Save(Token);

        var sent = Assert.Single(_f.Server.AppliedWorkflowOps);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""[{"op":"replace_node","node":"start","type":"schedule","title":"Schedule"}]"""), JsonNode.Parse(sent.Ops)), sent.Ops);
    }
}
