using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>What a run's token total counts (#4550): every node run's usage, whatever the node did, and the same total on the walk's side and the run page's.</summary>
[Lane(TestLane.Integration)]
public sealed class RunTokenTotalTests
{
    private const string Schema = """{"type":"object","required":["flagged"],"properties":{"flagged":{"type":"boolean"}}}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GraphSpec Asking(JsonObject config) => GraphRig.Spec("unlimited",
        [GraphRig.Node("start", "manual"), GraphRig.Node("ask", "prompt", config: config)],
        [GraphRig.Edge("start", "ask")]);

    private static async Task<RunTokens> Page(GraphRig rig, WorkflowRunId run)
    {
        var service = new GetWorkflowRunService(rig.Runs, rig.Workflows, new FakeLaunchFiles(), new FakeAgentNodeControl(), rig.FrozenBudgets);
        return (await service.Handle(new GetWorkflowRunRequest(run), Token)).Value.Tokens;
    }

    [Fact]
    public async Task A_replayed_run_walks_the_same_way_and_the_page_gives_the_same_total()
    {
        await using var rig = await GraphRig.StartAsync();
        rig.Model.TokensPerAnswer = 70;
        var workflow = await rig.Define(Asking(new JsonObject { ["prompt"] = "Say hi" }) with { Budget = new GraphBudget(1000) });
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");
        _ = await rig.Final(started.RunId, TimeSpan.FromMinutes(2));

        var history = await rig.Client.GetWorkflowHandle(started.RunId.Value).FetchHistoryAsync(new Temporalio.Client.WorkflowHistoryEventFetchOptions { Rpc = new Temporalio.Client.RpcOptions { CancellationToken = Token } });
        var replayer = GraphReplay.Replayer();
        var replayed = await replayer.ReplayWorkflowAsync(history, throwOnReplayFailure: false, Token);

        Assert.Null(replayed.ReplayFailure);   // why: the budget check adds no command, so the recorded history still lines up with the walk
        Assert.Equal(new RunTokens(Used: 70, Budget: 1000), await Page(rig, started.RunId));
    }

    [Fact]
    public async Task A_failure_after_spending_keeps_the_spent_tokens_in_the_sum()
    {
        await using var rig = await GraphRig.StartAsync();
        rig.Model.TokensPerAnswer = 40;   // "ok" is not the object the schema asks for, in the first answer and in the repair
        var workflow = await rig.Define(Asking(new JsonObject { ["prompt"] = "Check the day.", ["output"] = JsonNode.Parse(Schema) }));
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");

        var run = await rig.Final(started.RunId, TimeSpan.FromMinutes(2));
        var rows = (await rig.Runs.NodeRuns(started.RunId, Token)).Value;

        Assert.Equal(WorkflowRunStatus.Failed, run.Status);
        Assert.Equal(80L, NodeRunUsage.Total(rows));
        Assert.Equal(80L, (await Page(rig, started.RunId)).Used);
    }

    [Fact]
    public async Task A_repair_ask_counts_its_tokens_in_the_run_total()
    {
        await using var rig = await GraphRig.StartAsync();
        rig.Model.TokensPerAnswer = 40;
        rig.Model.Replies = ["Sure, it looks fine.", """{"flagged":false}"""];
        var workflow = await rig.Define(Asking(new JsonObject { ["prompt"] = "Check the day.", ["output"] = JsonNode.Parse(Schema) }));
        var started = await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited, """{"kind":"manual"}""");

        var run = await rig.Final(started.RunId, TimeSpan.FromMinutes(2));

        Assert.Equal(WorkflowRunStatus.Succeeded, run.Status);
        Assert.Equal(2, rig.Model.Calls);
        Assert.Equal(80L, (await Page(rig, started.RunId)).Used);   // the first answer and the repair
    }

    [Theory]
    [InlineData(false, 100)]
    [InlineData(true, 200)]
    public async Task A_run_agent_nodes_measured_tokens_count_toward_the_budget_of_the_next_step(bool switchAgent, int budget)
    {
        var runtime = new FakeAgentNodeRuntime { HistoryLimit = 1 };
        await using var rig = await GraphRig.StartAsync(runtime);
        rig.Budgets.Tokens = budget;   // each fake session measures 100 tokens
        var spec = GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("agent", "run_agent", config: new JsonObject { ["repo"] = "web", ["prompt"] = "check it", ["outputs"] = JsonNode.Parse("{}") }),
                GraphRig.Node("ask", "prompt", config: new JsonObject { ["prompt"] = "Say hi" })],
            [GraphRig.Edge("start", "agent"), GraphRig.Edge("agent", "ask")]);
        var workflow = await rig.Define(spec);
        var run = (await rig.Trigger(workflow, occurrence: 1, GraphConcurrency.Unlimited)).RunId;
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        if (switchAgent)
        {
            runtime.End(new AgentSessionState(AgentSessionEnd.UsageLimit));
            await runtime.ContinuationWatching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        }

        _ = await rig.Control.Report(run, new AgentNodeReport(AgentNodeRig.Agent, ItemIndex: 0, "{}", Human: false), Token);

        var final = await rig.Final(run, TimeSpan.FromMinutes(2));
        var rows = (await rig.Runs.NodeRuns(run, Token)).Value.ToDictionary(static r => r.NodeId.Value, StringComparer.Ordinal);

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        Assert.Equal((long)budget, NodeRunUsage.Tokens(rows["agent"].Usage));
        Assert.StartsWith("SND-GRAPH-135: ", rows["ask"].Error, StringComparison.Ordinal);
        Assert.Equal(0, rig.Model.Calls);
    }
}
