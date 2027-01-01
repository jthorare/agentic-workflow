using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Graphs;
using Temporalio.Client;

namespace Aw.Sindri.Tests.Workflows;

[Lane(TestLane.Integration)]
public sealed class GraphAgentLoopFailoverTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stall_continues_in_new_history_and_replay_preserves_the_pivot_budget()
    {
        var runtime = new FakeAgentNodeRuntime { HistoryLimit = 1 };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        var handle = rig.Client.GetWorkflowHandle(run.Value);
        var before = await handle.DescribeAsync();

        runtime.End(new(AgentSessionEnd.Stalled));
        await runtime.ContinuationWatching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        var after = await handle.DescribeAsync();
        Assert.NotEqual(before.RunId, after.RunId, StringComparer.Ordinal);
        runtime.EndContinuation(new(AgentSessionEnd.UsageLimit));
        Assert.Equal(WorkflowRunStatus.Failed, (await rig.Final(run)).Status);

        var replayer = GraphReplay.Replayer();
        foreach (var execution in new[] { before, after })
        {
            var history = await rig.Client.GetWorkflowHandle(run.Value, execution.RunId).FetchHistoryAsync();
            var replay = await replayer.ReplayWorkflowAsync(history, throwOnReplayFailure: false, Token);
            Assert.Null(replay.ReplayFailure);
        }

        Assert.Equal([0, 1, 2, 3, 4], runtime.Launches.Select(static launch => launch.TurnIndex));
        Assert.All(runtime.Launches.Skip(1), launch => Assert.NotNull(launch.Brief));
        Assert.Equal(runtime.Closes.Take(4).Select(static close => close.Launch), runtime.Launches.Skip(1).Select(static launch => launch.After), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Unreadable_quota_closes_the_session_without_pivot_or_recovery()
    {
        var runtime = new FakeAgentNodeRuntime { Recovered = new AgentNodeRecovered("{}", Reason: null) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        runtime.End(new(AgentSessionEnd.QuotaUnknown));

        Assert.Equal(WorkflowRunStatus.Failed, (await rig.Final(run)).Status);
        Assert.Contains("SND-QUOTA-002", (await AgentNodeRig.Row(rig, run)).Error, StringComparison.Ordinal);
        _ = Assert.Single(runtime.Launches);
        _ = Assert.Single(runtime.Closes);
    }

    [Fact]
    public async Task Exhausted_strong_quota_waits_for_the_owner_without_retrying_the_launch()
    {
        var runtime = new FakeAgentNodeRuntime { Failure = new AgentLaunchFailure(AgentLaunchFailureKind.Park, "SND-QUOTA-001", "Strong quota exhausted.") };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (rig.Questions.Posted.Count == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(25), limit.Token);
        }

        Assert.Equal(["Retry", "Stop"], Assert.Single(rig.Questions.Posted).Choices);
        var answer = new GraphAnswerInput("agent", Text: null, Choice: "Stop", "human:owner");
        _ = await rig.Client.GetWorkflowHandle(run.Value).ExecuteUpdateAsync<string>("Answer", [answer],
            new WorkflowUpdateOptions { Rpc = new RpcOptions { CancellationToken = limit.Token } });
        Assert.Equal(WorkflowRunStatus.Failed, (await rig.Final(run)).Status);
        _ = Assert.Single(runtime.Launches);
        Assert.Empty(runtime.Closes);
    }
}
