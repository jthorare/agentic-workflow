using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// A 'run_skill' node and the run's token budget (#5029): its session's tokens count toward the total, and a 'run_skill' node that would start once the total has reached the budget fails with
/// SND-GRAPH-135 and starts no session, in the run's walk and in a for_each body, as a 'run_agent' node does.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RunSkillTokenBudgetTests
{
    private static readonly SkillNodeEnded _passed = new(AgentSessionState.Live, "pass", """{"findings":"/r.md"}""", Failure: null);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Skill(string pr) => new() { ["skill"] = "review", ["repo"] = "web", ["inputs"] = new JsonObject { ["pr"] = pr }, ["timeout"] = "1h" };

    [Fact]
    public async Task A_run_skill_node_over_the_budget_fails_with_SND_GRAPH_135_and_starts_no_session()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        rig.Budgets.Tokens = 100;   // the fake session measures 100 tokens
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("first", "run_skill", config: Skill("{{trigger.pr}}")), GraphRig.Node("second", "run_skill", config: Skill("{{trigger.pr}}"))],
            [GraphRig.Edge("start", "first"), GraphRig.Edge("first", "second", "out")]));
        var run = (await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual","pr":"42"}""")).RunId;
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.EndSkill(_passed);

        var final = await rig.Final(run, TimeSpan.FromMinutes(2));
        var rows = (await rig.Runs.NodeRuns(run, Token)).Value.ToDictionary(static r => r.NodeId.Value, StringComparer.Ordinal);

        Assert.Equal(100L, NodeRunUsage.Tokens(rows["first"].Usage));
        Assert.Equal("first", Assert.Single(runtime.Launches).Node.Value);   // why: the first session's 100 reached the budget of 100, so the second session did not start
        Assert.Equal(NodeRunStatus.Failed, rows["second"].Status);
        Assert.StartsWith("SND-GRAPH-135: ", rows["second"].Error, StringComparison.Ordinal);
        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
    }

    [Fact]
    public async Task A_run_skill_in_a_for_each_body_starts_no_session_for_the_item_over_the_budget()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        rig.Budgets.Tokens = 100;
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("each", "for_each", config: new JsonObject { ["items"] = "{{trigger.items}}" }),
                GraphRig.Node("skill", "run_skill", onFailure: "skip-item", config: Skill("{{item}}")), GraphRig.Node("gather", "collect", config: new JsonObject { ["value"] = "{{skill.outcome}}" })],
            [GraphRig.Edge("start", "each"), GraphRig.Edge("each", "skill"), GraphRig.Edge("skill", "gather", "out")]));
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, new JsonObject { ["kind"] = "manual", ["items"] = new JsonArray("1", "2", "3") }.ToJsonString());
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.EndSkill(_passed);

        _ = await rig.Final(started.RunId, TimeSpan.FromMinutes(2));
        var rows = await rig.ItemRuns(started.RunId, "skill");

        Assert.Equal(NodeRunStatus.Succeeded, rows[1].Status);
        Assert.Equal([1], runtime.Launches.Select(static l => l.ItemIndex));   // why: item 1 used the whole budget of 100, so items 2 and 3 started no session
        Assert.Equal([NodeRunStatus.Failed, NodeRunStatus.Failed], [rows[2].Status, rows[3].Status]);
        Assert.StartsWith("SND-GRAPH-135: ", rows[2].Error, StringComparison.Ordinal);
    }
}
