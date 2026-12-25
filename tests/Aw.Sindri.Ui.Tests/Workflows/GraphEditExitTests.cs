using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A step with more than one exit (#5843): Connect to and Add step ask which one the connection leaves by.</summary>
[Lane(TestLane.Unit)]
public sealed class GraphEditExitTests
{
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this JSON
    private const string Blocks = """
        {"groups":[{"group":"AI","blocks":[{"type":"notify","title":"Notify","isTrigger":false,"config":[],"outputs":{},"branches":["out"],"exampleConfig":null,"exampleSpec":null}]}]}
        """;
#pragma warning restore MA0136

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<WorkflowsPageViewModel> Open(params string[] exits)
    {
        var found = Golden("workflows-slug", "found");
        found["summaries"]![0]!["exits"] = new JsonArray([.. exits.Select(static e => (JsonNode)e)]);
        _f.Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, found.ToJsonString());
        _f.Server.WorkflowBlocksAnswer = new RouteAnswer(HttpStatusCode.OK, Blocks);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        Assert.True(page.Runs.Graph!.SelectNode("start"));
        return page;
    }

    private void AssertSent(string ops)
    {
        var sent = Assert.Single(_f.Server.AppliedWorkflowOps);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ops), JsonNode.Parse(sent.Ops)), sent.Ops);
    }

    [Theory]
    [InlineData("noChange", """[{"op":"connect","from":"start","to":"agent","output":"noChange"}]""")]
    [InlineData("out", """[{"op":"connect","from":"start","to":"agent"}]""")]
    public async Task Connect_to_from_a_step_with_two_exits_asks_for_one_and_sends_it(string exit, string ops)
    {
        var page = await Open("out", "noChange");
        page.GraphEdit.BeginConnect();

        await page.GraphEdit.ConnectTo("agent", Token);

        Assert.True(page.GraphEdit.IsPickingExit);
        Assert.Equal(["out", "noChange"], page.GraphEdit.Exits.Select(static e => e.Name), StringComparer.Ordinal);
        Assert.Empty(_f.Server.AppliedWorkflowOps);

        await page.GraphEdit.PickExit(exit, Token);

        AssertSent(ops);
        Assert.False(page.GraphEdit.IsPickingExit);
    }

    [Fact]
    public async Task Adding_a_step_after_a_step_with_two_exits_connects_it_by_the_picked_one()
    {
        var page = await Open("true", "false");
        await page.GraphEdit.BeginAdd(Token);

        await page.GraphEdit.AddStep(page.GraphEdit.Groups[0].Blocks[0], Token);
        await page.GraphEdit.PickExit("false", Token);
        await page.Save(Token);

        AssertSent("""[{"op":"add_node","id":"notify_1","type":"notify"},{"op":"connect","from":"start","to":"notify_1","output":"false"}]""");
    }
}
