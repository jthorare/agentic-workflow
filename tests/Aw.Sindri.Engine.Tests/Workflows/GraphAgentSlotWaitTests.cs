using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows;
using Temporalio.Common;
using Temporalio.Worker;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A 'run_agent' node at its time limit gets back what its builds waited for a build slot, at most the limit again (#6323).</summary>
[Lane(TestLane.Integration)]
public sealed class GraphAgentSlotWaitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // why: the watch is an activity in flight, and the test server does not skip time while one is, so these run in real time with a short timeout the fake launch reports
    [Fact]
    public async Task A_node_with_a_wait_on_record_goes_on_past_its_limit_and_succeeds()
    {
        var runtime = new FakeAgentNodeRuntime { Timeout = TimeSpan.FromSeconds(4), SlotWait = TimeSpan.FromHours(1) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        await Task.Delay(TimeSpan.FromSeconds(5), Token);   // past the limit, inside what was given back
        var report = await rig.Control.Report(run, new AgentNodeReport(AgentNodeRig.Agent, 0, "{}", Human: false), Token);
        var final = await rig.Final(run);

        Assert.True(report.IsSuccess, report.IsError ? report.Error.Message : null);
        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
    }

    [Fact]
    public async Task A_node_with_no_wait_ends_at_its_limit()
    {
        var runtime = new FakeAgentNodeRuntime { Timeout = TimeSpan.FromSeconds(3) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);

        var final = await rig.Final(run);
        var error = (await AgentNodeRig.Row(rig, run)).Error;

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        Assert.Contains("timeout", error, StringComparison.Ordinal);
        Assert.DoesNotContain("build slot", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wait_longer_than_the_limit_ends_the_node_at_twice_the_limit()
    {
        var runtime = new FakeAgentNodeRuntime { Timeout = TimeSpan.FromSeconds(3), SlotWait = TimeSpan.FromHours(1) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        var clock = Stopwatch.StartNew();

        var final = await rig.Final(run, TimeSpan.FromSeconds(60));
        var elapsed = clock.Elapsed;

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        Assert.Contains("waited for a build slot", (await AgentNodeRig.Row(rig, run)).Error, StringComparison.Ordinal);
        Assert.InRange(elapsed, TimeSpan.FromSeconds(4.5), TimeSpan.FromSeconds(30));
        Assert.Equal(2, runtime.SlotAsks);
    }

    // why: a live run started before the patch must replay after the upgrade. The fixture is a timed-out run recorded with no slot-wait code in the path.
    [Fact]
    public async Task A_history_from_before_the_slot_wait_replays_unchanged()
    {
        var json = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Workflows", "Fixtures", "graph-agent-timeout-before-slot-wait.json"), Token);
        var replayer = new WorkflowReplayer(new WorkflowReplayerOptions().AddWorkflow<GraphWorkflow>());

        var result = await replayer.ReplayWorkflowAsync(WorkflowHistory.FromJson("before-slot-wait", json), throwOnReplayFailure: false, Token);

        Assert.Null(result.ReplayFailure);
        Assert.DoesNotContain("graph-slot-wait-1", json, StringComparison.Ordinal);
    }
}
