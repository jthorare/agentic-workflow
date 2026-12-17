using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// 'Re-run from here' through the real walk (#3204): the restored steps are decided before the walk starts, and a restored condition takes only the branch
/// its stored row says. Before, the walk counted a branch into a step with no row as taken, so a join fed by the condition's untaken branch ran.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RerunWalkTests
{
    [Fact]
    public async Task A_restored_condition_takes_only_its_stored_branch_so_a_join_on_its_other_branch_stays_skipped()
    {
        await using var rig = await GraphRig.StartAsync();
        var when = new JsonObject { ["when"] = "trigger.flag" };
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [
                GraphRig.Node("start", "manual"), GraphRig.Node("c", "condition", config: when), GraphRig.Node("y", "condition", config: (JsonObject)when.DeepClone()),
                GraphRig.Node("b", "echo"), GraphRig.Node("z", "echo"), GraphRig.Node("x", "echo"),
            ],
            [
                GraphRig.Edge("start", "c"), GraphRig.Edge("start", "y"), GraphRig.Edge("c", "b", "true"), GraphRig.Edge("c", "x", "false"),
                GraphRig.Edge("y", "z", "true"), GraphRig.Edge("y", "x", "false"),
            ]));
        var first = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual","flag":true}""");
        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Final(first.RunId)).Status);
        Assert.Equal(NodeRunStatus.Skipped, (await rig.NodeStatuses(first.RunId))["x"]);

        var rerun = await rig.Rerun(first.RunId, "y");
        var run = await rig.Final(rerun.Run);
        var nodes = await rig.NodeStatuses(rerun.Run);

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal(["start", "c", "b"], rerun.Restored);
        Assert.Equal(NodeRunStatus.Succeeded, nodes["z"]);
        Assert.Equal(NodeRunStatus.Skipped, nodes["x"]);   // why: c said true and y says true; c's 'false' edge is not taken just because x has no row in the new run
        Assert.DoesNotContain($"{rerun.Run.Value}/x", rig.Blocks.Log, StringComparer.Ordinal);
        Assert.DoesNotContain($"{rerun.Run.Value}/b", rig.Blocks.Log, StringComparer.Ordinal);   // b is restored, not run again
    }

    [Fact]
    public async Task A_re_run_from_the_trigger_step_restores_nothing_and_walks_every_step_with_the_source_triggers_fields()
    {
        await using var rig = await GraphRig.StartAsync();
        var workflow = await rig.Define(GraphRig.Spec("unlimited", [GraphRig.Node("start", "manual"), GraphRig.Node("a", "echo"), GraphRig.Node("b", "echo")], [GraphRig.Edge("start", "a"), GraphRig.Edge("a", "b")]));
        var first = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual","flag":true}""");
        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Final(first.RunId)).Status);

        var rerun = await rig.Rerun(first.RunId, "start");
        var run = await rig.Final(rerun.Run);
        var nodes = await rig.NodeStatuses(rerun.Run);

        Assert.Empty(rerun.Restored);   // the trigger step has nothing before it: RerunPlan takes no row, so the starter has an empty restore to skip
        Assert.Equal(["start", "a", "b"], rerun.Rerun);
        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.All(["start", "a", "b"], node => Assert.Equal(NodeRunStatus.Succeeded, nodes[node]));
        Assert.Contains($"{rerun.Run.Value}/a", rig.Blocks.Log, StringComparer.Ordinal);
        Assert.Contains($"{rerun.Run.Value}/b", rig.Blocks.Log, StringComparer.Ordinal);
        Assert.True(JsonNode.Parse(run.Trigger)!["flag"]!.GetValue<bool>());   // the source trigger's fields stay at the top of the re-run's trigger
    }

    // #5218: the re-run of a test run is a test run too. The fake session has already ended well, so a re-run that went live would succeed, with one launch and two writes.
    [Fact]
    public async Task A_re_run_of_a_test_run_walks_its_steps_again_and_writes_and_launches_nothing()
    {
        var runtime = new FakeAgentNodeRuntime { Recovered = new AgentNodeRecovered("{}", Reason: null) };
        runtime.End(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 0));
        await using var rig = await GraphRig.StartAsync(runtime);
        runtime.RunRows = rig.Runs;
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [
                GraphRig.Node("start", "manual"), GraphRig.Node("a", "echo"), GraphRig.Node("agent", "run_agent", config: new JsonObject { ["repo"] = "web", ["prompt"] = "check it" }),
                GraphRig.Node("tell", "notify", config: new JsonObject { ["title"] = "Main gate red" }), GraphRig.Node("make", "create_item", config: new JsonObject { ["title"] = "Fix the drift" }),
            ],
            [GraphRig.Edge("start", "a"), GraphRig.Edge("a", "agent"), GraphRig.Edge("agent", "tell"), GraphRig.Edge("tell", "make")]));
        var first = await rig.TriggerTest(workflow, WorkflowRunNumbers.TestFirst);
        Assert.Equal(WorkflowRunStatus.Succeeded, (await rig.Final(first.RunId)).Status);

        var rerun = await rig.Rerun(first.RunId, "agent");
        var run = await rig.Final(rerun.Run);
        var nodes = await rig.NodeStatuses(rerun.Run);

        Assert.Empty(runtime.Launches);
        Assert.Empty(rig.Ports.Notified);
        Assert.Empty(rig.Ports.Created);
        Assert.Equal(WorkflowRunMode.Test, run.Mode);
        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal(["agent", "tell", "make"], rerun.Rerun);
        Assert.All(rerun.Rerun, node => Assert.Equal(NodeRunStatus.Succeeded, nodes[node]));   // why: the steps did run, so nothing written is not nothing walked
    }
}
