using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.GetWorkflowRun;

/// <summary>#4785: the run read marks a re-run's rows that were copied from the source run, not run again.</summary>
[Lane(TestLane.Unit)]
public sealed class GetWorkflowRunRestoredTests
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("rerun-demo");
    private static readonly WorkflowRunId _source = WorkflowRunId.Of(_slug, 1, 1);
    private static readonly WorkflowRunId _rerun = WorkflowRunId.Of(_slug, 1, 2);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<GetWorkflowRunResponse> Read(WorkflowRunId run)
    {
        var clock = new FakeTimeProvider();
        var runs = new InMemoryWorkflowRunStore(clock);
        var workflows = new InMemoryWorkflowStore(clock);
        var spec = new GraphSpec(Version: 1, Name: "Rerun demo", Description: null, Concurrency: null, Resources: null,
            Nodes: [Node("start"), Node("greet"), Node("boom")],
            Edges: [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("greet")), new GraphEdge(NodeId.From("greet"), Output: null, NodeId.From("boom"))]);
        _ = (await workflows.Create(_id, _slug, spec, "owner", Token)).Value;
        var now = clock.GetUtcNow();
        _ = (await runs.Insert(new WorkflowRun(_source, _id, 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Failed, Outputs: null, Error: "x", ItemId: null, now, now), Token)).Value;
        var trigger = "{\"kind\":\"rerun\",\"of\":\"" + _source.Value + "\",\"fromNode\":\"boom\"}";
        _ = (await runs.Insert(new WorkflowRun(_rerun, _id, 1, trigger, WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, now, now), Token)).Value;
        foreach (var owner in new[] { _source, _rerun })
        {
            foreach (var node in new[] { "start", "greet", "boom" })
            {
                _ = (await runs.RecordNodeRun(new NodeRun(owner, NodeId.From(node), 0, NodeRunStatus.Succeeded, Input: null, Output: "{}", Truncated: false, Error: null, Usage: null), Token)).Value;
            }
        }

        var service = new GetWorkflowRunService(runs, workflows, new FakeLaunchFiles(), new FakeAgentNodeControl());
        var result = await service.Handle(new GetWorkflowRunRequest(run), Token);

        Assert.True(result.IsSuccess);
        return result.Value;
    }

    private static GraphNode Node(string id) => new(NodeId.From(id), "code", Title: null, []);

    [Fact]
    public async Task A_rerun_marks_the_steps_before_the_chosen_one_as_restored_and_the_rest_as_run_again()
    {
        var read = await Read(_rerun);

        var restored = read.Nodes.ToDictionary(static n => n.Node.Value, static n => n.Restored, StringComparer.Ordinal);
        Assert.True(restored["start"]);
        Assert.True(restored["greet"]);
        Assert.False(restored["boom"]);
    }

    [Fact]
    public async Task A_first_run_has_no_restored_step()
    {
        var read = await Read(_source);

        Assert.All(read.Nodes, static n => Assert.False(n.Restored));
    }
}
