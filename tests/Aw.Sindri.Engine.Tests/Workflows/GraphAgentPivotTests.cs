using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A run_agent session closes before its work continues on another agent.</summary>
[Lane(TestLane.Integration)]
public sealed class GraphAgentPivotTests
{
    private static readonly string[] _turnEvents = ["launch-returned", "close"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static AgentSessionState Limit => new(AgentSessionEnd.UsageLimit);

    [Fact]
    public async Task Each_session_closes_before_the_next_and_four_pivots_are_the_limit()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.End(Limit);
        await runtime.ContinuationWatching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.EndContinuation(Limit);
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        Assert.Contains("usage limit", (await AgentNodeRig.Row(rig, run)).Error, StringComparison.Ordinal);
        Assert.Equal([false, true, true, true, true], runtime.Launches.Select(static l => l.Pivot));
        Assert.Equal(Enumerable.Repeat(_turnEvents, 5).SelectMany(static pair => pair), runtime.Order, StringComparer.Ordinal);
        Assert.Equal(5, runtime.Closes.Select(static close => close.Launch).Distinct(StringComparer.Ordinal).Count());
        Assert.All(runtime.Closes, close => Assert.Equal(runtime.Closes[0].StartHead, close.StartHead));
    }

    [Fact]
    public async Task A_requested_switch_closes_the_session_and_starts_the_continuation()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.End(new(AgentSessionEnd.SwitchRequested));
        await runtime.ContinuationWatching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.EndContinuation(new(AgentSessionEnd.Exit));
        _ = await rig.Final(run);

        Assert.Equal([null, "claude-code"], runtime.Launches.Select(static l => l.From), StringComparer.Ordinal);
        Assert.Equal(["launch-returned", "close", "launch-returned", "close"], runtime.Order);
    }

    [Fact]
    public async Task A_picked_agent_and_model_reach_only_the_next_launch()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.End(new(AgentSessionEnd.SwitchRequested) { Pick = new SwitchPick("claude-code", "haiku") });
        await runtime.ContinuationWatching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        runtime.EndContinuation(Limit);
        _ = await rig.Final(run);

        Assert.Equal([(null, null), ("claude-code", "haiku"), (null, null)], runtime.Launches.Take(3).Select(static l => (l.To, l.ToModel)));
    }

    [Fact]
    public async Task A_continuation_that_does_not_start_fails_the_node_with_both_reasons()
    {
        var runtime = new FakeAgentNodeRuntime { ContinuationFailure = new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, "SND-LAUNCH-003", "codex is not set up") };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.End(Limit);
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        var error = (await AgentNodeRig.Row(rig, run)).Error;
        Assert.Contains("usage limit", error, StringComparison.Ordinal);
        Assert.Contains("codex is not set up", error, StringComparison.Ordinal);
    }
}
