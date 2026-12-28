using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A 'run_agent' node at its time limit gets back the time Sindri was stopped: its agent went on working then (issue 6025).</summary>
[Lane(TestLane.Integration)]
public sealed class GraphAgentDowntimeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // why: the watch is an activity in flight, and the test server does not skip time while one is, so these run in real time with a short timeout the fake launch reports
    [Fact]
    public async Task A_node_goes_on_past_its_limit_by_the_time_Sindri_was_stopped_and_succeeds()
    {
        var runtime = new FakeAgentNodeRuntime { Timeout = TimeSpan.FromSeconds(4), DownFor = TimeSpan.FromHours(1) };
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
    public async Task A_stop_is_given_back_once_and_the_node_then_ends_at_its_limit()
    {
        var runtime = new FakeAgentNodeRuntime { Timeout = TimeSpan.FromSeconds(3), DownFor = TimeSpan.FromSeconds(3) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        var clock = Stopwatch.StartNew();

        var final = await rig.Final(run, TimeSpan.FromSeconds(60));
        var elapsed = clock.Elapsed;

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        Assert.Contains("timeout", (await AgentNodeRig.Row(rig, run)).Error, StringComparison.Ordinal);
        Assert.InRange(elapsed, TimeSpan.FromSeconds(4.5), TimeSpan.FromSeconds(30));
        Assert.Equal(2, runtime.DownAsks);
    }
}
