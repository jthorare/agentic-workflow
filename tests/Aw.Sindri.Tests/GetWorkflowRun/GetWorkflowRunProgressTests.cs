using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.GetWorkflowRun;

/// <summary>Issue 6293: the run read says since when a step runs and what its agent is doing.</summary>
[Lane(TestLane.Unit)]
public sealed class GetWorkflowRunProgressTests
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("build");
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(_slug, 1, 7);
    private static readonly NodeId _agent = NodeId.From("build");
    private static readonly DateTimeOffset _start = new(2026, 11, 14, 8, 40, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(_start);
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly InMemoryWorkflowStore _workflows;
    private readonly FakeLaunchFiles _files = new();
    private readonly FakeAgentNodeControl _control = new();

    public GetWorkflowRunProgressTests()
    {
        _runs = new InMemoryWorkflowRunStore(_clock);
        _workflows = new InMemoryWorkflowStore(_clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_running_step_says_since_when_it_runs_and_that_its_agent_waits_for_a_build_slot()
    {
        await Insert(NodeRunStatus.Running, ended: null);
        _files.LockWaits[NodeRunAddress.Of(_run, _agent).Launch()] = new LaunchLockWait("heavy-job", _start.AddMinutes(1), _start.AddMinutes(20));

        var answer = await Read();
        var step = answer.Nodes.Single(static n => n.Node == _agent);

        Assert.Equal((_start, 1260d), (step.StartedAt, step.RunningSeconds));
        Assert.Equal(("waiting for a build slot", _start.AddMinutes(1)), (step.Activity?.Doing, step.Activity?.Since));
        Assert.Contains("running  for 21m  (waiting for a build slot since 2026-11-14 08:41", WfReadText.Run(CliPayload<Contracts.Workflows.Http.GetWorkflowRunResponse>.Read(answer)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_running_step_whose_test_run_waits_for_the_qa_stack_names_that_lock()
    {
        await Insert(NodeRunStatus.Running, ended: null);
        _files.LockWaits[NodeRunAddress.Of(_run, _agent).Launch()] = new LaunchLockWait("qa-stack", _start.AddMinutes(1), _start.AddMinutes(20));

        var step = (await Read()).Nodes.Single(static n => n.Node == _agent);

        Assert.Equal("queued for the qa-stack lock", step.Activity?.Doing);
    }

    [Fact]
    public async Task A_running_step_whose_agent_runs_a_command_says_so()
    {
        await Insert(NodeRunStatus.Running, ended: null);
        _files.SetToolRunning(NodeRunAddress.Of(_run, _agent).Launch(), running: true);

        var step = (await Read()).Nodes.Single(static n => n.Node == _agent);

        Assert.Equal("running a command or tool", step.Activity?.Doing);
    }

    [Fact]
    public async Task A_step_that_ended_has_neither_a_running_time_nor_an_activity()
    {
        await Insert(NodeRunStatus.Succeeded, ended: _start.AddMinutes(2));
        _files.SetToolRunning(NodeRunAddress.Of(_run, _agent).Launch(), running: true);

        var step = (await Read()).Nodes.Single(static n => n.Node == _agent);

        Assert.Equal((null, null, null), (step.StartedAt, step.RunningSeconds, step.Activity));
    }

    private async Task<GetWorkflowRunResponse> Read()
    {
        _control.Wait(_agent);
        var service = new GetWorkflowRunService(_runs, _workflows, _files, _control, sources: new RunReadSources(_clock));
        return (await service.Handle(new GetWorkflowRunRequest(_run), Token)).Value;
    }

    private async Task Insert(NodeRunStatus status, DateTimeOffset? ended)
    {
        var spec = new GraphSpec(Version: 1, Name: "Build", Description: null, Concurrency: null, Resources: null,
            Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, []), new GraphNode(_agent, "run_agent", "Build", new JsonObject { ["prompt"] = "go" })],
            Edges: [new GraphEdge(NodeId.From("start"), Output: null, _agent)]);
        _ = (await _workflows.Create(_id, _slug, spec, "owner", Token)).Value;
        _ = (await _runs.Insert(new WorkflowRun(_run, _id, 1, "{\"kind\":\"manual\",\"by\":\"owner\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, _start, EndedAt: null), Token)).Value;
        _ = (await _runs.RecordNodeRun(new NodeRun(_run, _agent, 0, status, Input: null, Output: null, Truncated: false, Error: null, Usage: null, Raw: null, _start, ended), Token)).Value;
        _clock.Advance(TimeSpan.FromMinutes(21));
    }
}
