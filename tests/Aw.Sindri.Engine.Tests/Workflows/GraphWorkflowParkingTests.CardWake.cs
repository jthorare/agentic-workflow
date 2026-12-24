using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>The 'board_card_wake' park (issue 5979): no second event comes for a red commit, so the run itself asks again until somebody can be woken.</summary>
public sealed partial class GraphWorkflowParkingTests
{
    [Fact]
    public async Task A_card_wake_node_asks_again_on_a_timer_until_somebody_can_be_woken()
    {
        var port = new FakeBoardWakePort { BusyFor = 2 };
        port.Put("acme/api#42", BoardCardId.From("crd-1"), new BoardWakeCase());
        await using var rig = await GraphRig.StartAsync([new BoardCardWakeBlock(port)]);
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("wake", BoardCardWakeBlock.TypeName, config: new JsonObject { ["pr"] = "acme/api#42", ["headSha"] = "abc1234" }), GraphRig.Node("fix", "echo")],
            [GraphRig.Edge("start", "wake"), GraphRig.Edge("wake", "fix", "start")]));

        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited);
        await WaitUntilRunning(rig, started.RunId, "wake");
        await SkipUntilEnded(rig, started.RunId, TimeSpan.FromMinutes(6));
        var result = await Result(rig, started.RunId);
        var history = await rig.Client.GetWorkflowHandle(started.RunId.Value).FetchHistoryAsync();

        Assert.Equal(WorkflowRunStatus.Succeeded, result.Status);
        Assert.Equal(3, port.Asked.Count);
        Assert.Equal(2, history.Events.Count(static e => e.TimerStartedEventAttributes != null && e.TimerStartedEventAttributes.StartToFireTimeout.ToTimeSpan() == TimeSpan.FromMinutes(5)));
        Assert.Equal([$"{rig.Slug}@1:1/fix"], rig.Blocks.Log);
    }
}
