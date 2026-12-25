using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A 'run_agent' node in the graph workflow (PR 7): launch, the report that ends it, recovery from the output folder, and a launch that fails.</summary>
[Lane(TestLane.Integration)]
public sealed class GraphAgentNodeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_test_stand_in_completes_without_watching_or_closing_a_session()
    {
        var runtime = new FakeAgentNodeRuntime { AgentStandIn = """{"summary":"(test) summary","would":["would have: run agent in web"]}""" };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig, """{"summary":"string"}""");

        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        Assert.Empty(runtime.Launches);
        Assert.False(runtime.Watching.IsCompleted);
        Assert.Empty(runtime.Closes);
        Assert.Equal("(test) summary", (await rig.NodeOutput(run, "agent"))!["summary"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_report_ends_the_node_with_the_declared_outputs_and_the_standard_fields()
    {
        var runtime = new FakeAgentNodeRuntime();
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig, """{"drifted":"boolean"}""");
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        var delivered = await rig.Control.Report(run, new AgentNodeReport(AgentNodeRig.Agent, ItemIndex: 0, """{"drifted":true}""", Human: false), Token);
        var final = await rig.Final(run);

        Assert.True(delivered.IsSuccess, delivered.IsError ? delivered.Error.Message : null);
        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        var row = await AgentNodeRig.Row(rig, run);
        Assert.Equal(NodeRunStatus.Succeeded, row.Status);
        var output = JsonNode.Parse(row.Output!)!;
        Assert.True(output["drifted"]!.GetValue<bool>());
        Assert.Equal("succeeded", output["status"]!.GetValue<string>());
        Assert.Equal($"wf/{rig.Slug}/1-1-agent/work", output["branch"]!.GetValue<string>());
        Assert.Equal("def4567", output["commit"]!.GetValue<string>());
        Assert.Equal("agent-session-1", output["sessionId"]!.GetValue<string>());
        Assert.Equal(100, output["usage"]!["tokens"]!.GetValue<int>());
        var launch = NodeRunAddress.Of(run, AgentNodeRig.Agent).Launch().Value;
        Assert.Equal(launch, Assert.Single(runtime.Closes).Launch);
        Assert.True(runtime.Closes[0].Measure);
        _ = Assert.Single(runtime.Launches);
    }

    [Fact]
    public async Task A_launch_that_fails_fails_the_node_with_its_code_and_starts_no_watch()
    {
        var runtime = new FakeAgentNodeRuntime { Failure = new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, "SND-LAUNCH-004", "the repo is not in the profile") };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig);

        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        var row = await AgentNodeRig.Row(rig, run);
        Assert.Equal(NodeRunStatus.Failed, row.Status);
        Assert.Contains("SND-LAUNCH-004", row.Error, StringComparison.Ordinal);
        Assert.False(runtime.Watching.IsCompleted);
    }

    [Fact]
    public async Task A_session_that_ended_with_its_outputs_in_the_folder_completes_the_node()
    {
        var runtime = new FakeAgentNodeRuntime { Recovered = new AgentNodeRecovered("""{"drifted":false}""", Reason: null) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig, """{"drifted":"boolean"}""");
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.End(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 0));
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        Assert.False(JsonNode.Parse((await AgentNodeRig.Row(rig, run)).Output!)!["drifted"]!.GetValue<bool>());
    }

    /// <summary>An agent that stays at its prompt wrote its outputs while Sindri was stopped (issue 6716): the idle sweep ends the session, the step completes and the session is closed.</summary>
    [Fact]
    public async Task An_idle_session_with_its_outputs_in_the_folder_completes_the_node_and_is_closed()
    {
        var runtime = new FakeAgentNodeRuntime { Recovered = new AgentNodeRecovered("""{"drifted":false}""", Reason: null) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig, """{"drifted":"boolean"}""");
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.End(new AgentSessionState(AgentSessionEnd.Idle));
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        _ = Assert.Single(runtime.Closes);
    }

    /// <summary>A step with a pending timer waits for it when its session ends, but not when the agent already reported the step as done while Sindri was stopped (issue 6716).</summary>
    [Fact]
    public async Task A_report_kept_while_Sindri_was_stopped_ends_a_node_that_has_a_timer()
    {
        var runtime = new FakeAgentNodeRuntime { Recovered = new AgentNodeRecovered("""{"drifted":false}""", Reason: null, Reported: true) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await StartWithTimer(rig, runtime);

        runtime.End(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 0));
        var final = await rig.Final(run, TimeSpan.FromSeconds(30));

        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        _ = Assert.Single(runtime.Launches);
    }

    [Fact]
    public async Task Files_without_a_kept_report_leave_a_node_with_a_timer_waiting()
    {
        var runtime = new FakeAgentNodeRuntime { Recovered = new AgentNodeRecovered("""{"drifted":false}""", Reason: null) };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await StartWithTimer(rig, runtime);

        runtime.End(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 0));
        await Task.Delay(TimeSpan.FromSeconds(2), Token);   // time enough to end the node from the folder, were that wrongly done
        var report = await rig.Control.Report(run, new AgentNodeReport(AgentNodeRig.Agent, 0, """{"drifted":true}""", Human: false), Token);
        var final = await rig.Final(run);

        Assert.True(report.IsSuccess, report.IsError ? report.Error.Message : null);
        Assert.Equal(WorkflowRunStatus.Succeeded, final.Status);
        Assert.True(JsonNode.Parse((await AgentNodeRig.Row(rig, run)).Output!)!["drifted"]!.GetValue<bool>());
    }

    private static async Task<WorkflowRunId> StartWithTimer(GraphRig rig, FakeAgentNodeRuntime runtime)
    {
        var run = await AgentNodeRig.Start(rig, """{"drifted":"boolean"}""");
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);
        await rig.Client.GetWorkflowHandle(run.Value).SignalAsync("agent-timer", [new AgentTimerSignal(AgentNodeRig.Agent.Value, 0, "TMR-" + new string('a', 32), Fired: false)]);
        return run;
    }

    [Fact]
    public async Task A_session_that_ended_with_nothing_to_recover_fails_the_node_with_exit_and_the_reason()
    {
        var runtime = new FakeAgentNodeRuntime { Recovered = new AgentNodeRecovered(Outputs: null, Reason: "the agent finished but its result was not recorded: /home/nodes/run/.sindri-out") };
        await using var rig = await GraphRig.StartAsync(runtime);
        var run = await AgentNodeRig.Start(rig, """{"drifted":"boolean"}""");
        await runtime.Watching.WaitAsync(TimeSpan.FromSeconds(30), Token);

        runtime.End(new AgentSessionState(AgentSessionEnd.Exit, ExitCode: 1));
        var final = await rig.Final(run);

        Assert.Equal(WorkflowRunStatus.Failed, final.Status);
        var error = (await AgentNodeRig.Row(rig, run)).Error;
        Assert.Contains("exit", error, StringComparison.Ordinal);
        Assert.Contains(".sindri-out", error, StringComparison.Ordinal);
        Assert.True(Assert.Single(runtime.Closes).Measure);
    }
}
