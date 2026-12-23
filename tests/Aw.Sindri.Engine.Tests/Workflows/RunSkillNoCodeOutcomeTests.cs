using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>SND-CARD-OUTCOME: a 'run_skill' step that ends without a pull request. Done runs nothing after it; a session that ends on a question fails with the question.</summary>
[Lane(TestLane.Integration)]
public sealed class RunSkillNoCodeOutcomeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Skill() => new() { ["skill"] = "review", ["repo"] = "web", ["inputs"] = new JsonObject { ["pr"] = "1" }, ["timeout"] = "1h", ["reportVersion"] = 1 };

    private static async Task<(WorkflowRun Run, Dictionary<string, NodeRun> Rows, FakeAgentNodeRuntime Runtime)> Walk(SkillNodeEnded ended)
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var workflow = await rig.Define(GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("fix", "run_skill", config: Skill()), GraphRig.Node("next", "run_skill", config: Skill())],
            [GraphRig.Edge("start", "fix"), GraphRig.Edge("fix", "next", "out")]));
        var run = (await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""")).RunId;
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.EndSkill(ended);
        var final = await rig.Final(run, TimeSpan.FromMinutes(2));
        return (final, (await rig.Runs.NodeRuns(run, Token)).Value.ToDictionary(static r => r.NodeId.Value, StringComparer.Ordinal), runtime);
    }

    [Fact]
    public async Task A_done_report_finishes_the_run_and_runs_nothing_after_the_step()
    {
        var (run, rows, runtime) = await Walk(new SkillNodeEnded(AgentSessionState.Live, "no_code", """{"report":{"kind":"done","summary":"Expected behavior."}}""", Failure: null));

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal(NodeRunStatus.Succeeded, rows["fix"].Status);
        Assert.Contains("Expected behavior.", rows["fix"].Output, StringComparison.Ordinal);
        Assert.Equal(NodeRunStatus.Skipped, rows["next"].Status);
        Assert.Single(runtime.Launches);
    }

    [Fact]
    public void A_done_report_over_unpublished_changes_is_ready_to_publish_and_not_finished()
    {
        var address = NodeRunAddress.Of(WorkflowRunId.From("fix@1:1"), NodeId.From("fix"), 0);
        var closed = new AgentNodeClosed(Tokens: 1, EmptyDiff: false, Commit: "abc", AgentSession: null) { Unpublished = true };

        var outcome = GraphAgentLoop.FinishSkill(new GraphAgentLoop.SkillFinish(Input: null, new AgentNodeEnding("{}", Failure: null), "no_code", address, closed) { Branch = "work/x" });

        Assert.Equal(NodeRunStatus.Failed, outcome.Status);
        Assert.Contains("ready to publish, not finished", outcome.Error, StringComparison.Ordinal);
        Assert.Contains("work/x", outcome.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_session_that_goes_idle_on_a_question_fails_with_the_question()   // GH-5696-PH2
    {
        var idle = new AgentSessionState(AgentSessionEnd.Idle, ExitCode: null, Detail: null);

        var (_, rows, _) = await Walk(new SkillNodeEnded(idle, Outcome: null, Outputs: null, Failure: null) { Question = "May I publish?" });

        Assert.Equal("waiting: May I publish?", rows["fix"].Error);
    }
}
