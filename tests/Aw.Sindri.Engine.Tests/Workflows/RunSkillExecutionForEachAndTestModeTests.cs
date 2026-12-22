using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A 'run_skill' node in the graph workflow (#4915): the result's outcome picks the edge, the outputs reach the next node, a block-author bug fails the node, one session per for_each item, and a test run's stand-in.</summary>
[Lane(TestLane.Integration)]
public sealed class RunSkillExecutionForEachAndTestModeTests
{
    private static readonly NodeId _skill = NodeId.From("skill");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Config() => new() { ["skill"] = "review", ["repo"] = "web", ["inputs"] = new JsonObject { ["pr"] = "{{trigger.pr}}" }, ["timeout"] = "2h" };

    // start -> skill -(pass)-> passed, skill -(needsChanges)-> fix, skill -(out)-> always
    private static async Task<WorkflowRunId> StartBranching(GraphRig rig)
    {
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("skill", "run_skill", config: Config()),
                GraphRig.Node("passed", "collect", config: new JsonObject { ["value"] = "{{skill.findings}}" }), GraphRig.Node("fix", "collect", config: new JsonObject { ["value"] = "{{skill.outcome}}" }),
                GraphRig.Node("always", "collect", config: new JsonObject { ["value"] = "{{skill.status}}" })],
            [GraphRig.Edge("start", "skill"), GraphRig.Edge("skill", "passed", "pass"), GraphRig.Edge("skill", "fix", "needsChanges"), GraphRig.Edge("skill", "always", "out")]));
        return (await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual","pr":"42"}""")).RunId;
    }

    [Fact]
    public async Task A_finished_result_leaves_by_out_and_its_outcome_with_the_outputs_for_the_next_node()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await StartBranching(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.EndSkill(new SkillNodeEnded(AgentSessionState.Live, "pass", """{"findings":"/home/nodes/run/review.md"}""", Failure: null));
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        var output = (await rig.NodeOutput(run, "skill"))!;
        Assert.Equal("pass", output["outcome"]!.GetValue<string>());
        Assert.Equal("/home/nodes/run/review.md", output["findings"]!.GetValue<string>());
        Assert.Equal("succeeded", output["status"]!.GetValue<string>());
        Assert.Equal("def4567", output["commit"]!.GetValue<string>());
        var rows = (await rig.Runs.NodeRuns(run, Token)).Value;
        Assert.Contains(rows, static r => r.NodeId.Value == "passed" && r.Status == NodeRunStatus.Succeeded);
        Assert.Contains(rows, static r => r.NodeId.Value == "always" && r.Status == NodeRunStatus.Succeeded);
        Assert.DoesNotContain(rows, static r => r.NodeId.Value == "fix" && r.Status == NodeRunStatus.Succeeded);
        Assert.Equal(NodeRunAddress.Of(run, _skill).Launch().Value, Assert.Single(runtime.SkillWatches).Launch);
        Assert.True(Assert.Single(runtime.Closes).Measure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_withheld_push_tells_the_owner_what_to_do_however_the_skill_ends(bool fails)
    {
        const string note = "push withheld: any commits stay on local branch wf/push/1/work";
        var runtime = new FakeAgentNodeRuntime { PushWithheld = note };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await StartBranching(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.EndSkill(fails
            ? new SkillNodeEnded(AgentSessionState.Live, Outcome: null, Outputs: null, "SND-SKILL-003: push refused")
            : new SkillNodeEnded(AgentSessionState.Live, "pass", """{"findings":"/r.md"}""", Failure: null));
        _ = await rig.Final(run);

        if (fails)
        {
            Assert.Contains(note, (await rig.Runs.NodeRuns(run, Token)).Value.Single(static r => r.NodeId == _skill).Error, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(note, (await rig.NodeOutput(run, "skill"))!["pushWithheld"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task A_block_author_bug_fails_the_node_with_its_code_and_closes_the_run()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await StartBranching(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.EndSkill(new SkillNodeEnded(AgentSessionState.Live, Outcome: null, Outputs: null, "SND-SKILL-003: the result's verdict 'MAYBE' is not in the block's map"));
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        var row = (await rig.Runs.NodeRuns(run, Token)).Value.Single(static r => r.NodeId == _skill);
        Assert.Equal(NodeRunStatus.Failed, row.Status);
        Assert.Contains("SND-SKILL-003", row.Error, StringComparison.Ordinal);
        _ = Assert.Single(runtime.Closes);
    }

    [Fact]
    public async Task A_session_that_ends_with_no_finished_result_fails_the_node()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await StartBranching(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.EndSkill(new SkillNodeEnded(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 0), Outcome: null, Outputs: null, Failure: null));
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        Assert.Contains("without a finished result", (await rig.Runs.NodeRuns(run, Token)).Value.Single(static r => r.NodeId == _skill).Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_skill_in_a_for_each_body_launches_one_session_per_item()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("each", "for_each", config: new JsonObject { ["items"] = "{{trigger.items}}" }),
                GraphRig.Node("skill", "run_skill", config: new JsonObject { ["skill"] = "review", ["repo"] = "web", ["inputs"] = new JsonObject { ["pr"] = "{{item}}" }, ["timeout"] = "1h" }),
                GraphRig.Node("gather", "collect", config: new JsonObject { ["value"] = "{{skill.outcome}}" })],
            [GraphRig.Edge("start", "each"), GraphRig.Edge("each", "skill"), GraphRig.Edge("skill", "gather", "out")]));

        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, new JsonObject { ["kind"] = "manual", ["items"] = new JsonArray("1", "2") }.ToJsonString());
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.EndSkill(new SkillNodeEnded(AgentSessionState.Live, "pass", """{"findings":"/r.md"}""", Failure: null));
        var run = await rig.Final(started.RunId);
        var rows = await rig.ItemRuns(started.RunId, "skill");

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal([1, 2], runtime.Launches.Select(static l => l.ItemIndex).Order());
        Assert.Equal([NodeRunStatus.Succeeded, NodeRunStatus.Succeeded], [rows[1].Status, rows[2].Status]);
        var expected = Enumerable.Range(1, 2).Select(i => NodeRunAddress.Of(started.RunId, _skill, i).Launch().Value).Order(StringComparer.Ordinal).ToList();
        Assert.True(expected.SequenceEqual(runtime.SkillWatches.Select(static w => w.Launch).Order(StringComparer.Ordinal), StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_test_run_stand_in_starts_no_session_and_takes_the_success_branch()
    {
        var stand = """{"findings":"(test) findings","outcome":"pass","status":"succeeded","would":["would have: run skill review in web with pr"]}""";
        var runtime = new FakeAgentNodeRuntime { SkillStandIn = (stand, ["out", "pass"]) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await StartBranching(rig);

        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        Assert.Empty(runtime.SkillWatches);
        Assert.Empty(runtime.Closes);
        Assert.Contains("would have: run skill review", (await rig.NodeOutput(run, "skill"))!.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains((await rig.Runs.NodeRuns(run, Token)).Value, static r => r.NodeId.Value == "passed" && r.Status == NodeRunStatus.Succeeded);
    }
}
