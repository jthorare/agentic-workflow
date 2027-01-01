using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A block that peeks at a node that failed and continued gets no value and does not fail for it (issue 6774).</summary>
[Lane(TestLane.Unit)]
public sealed class PeekedContinuedFailureTests
{
    [Fact]
    public void A_peek_at_a_node_that_failed_and_continued_is_no_value_and_no_failure()
    {
        var spec = GraphRig.Spec("unlimited",
            [GraphRig.Node("start", "manual"), GraphRig.Node("a", "fail", onFailure: "continue"), GraphRig.Node("b", "echo")],
            [GraphRig.Edge("start", "a"), GraphRig.Edge("a", "b")]);
        var run = new WorkflowRun(WorkflowRunId.Of(WorkflowSlug.From("morning-check"), 1, 1), WorkflowId.From("WF-00000000000000000000000000000001"), 1, new JsonObject { ["kind"] = "manual" }.ToJsonString(), WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, DateTimeOffset.UnixEpoch, EndedAt: null);
        var scope = new GraphNodeScope(run, spec, [new NodeRun(run.Id, NodeId.From("a"), 0, NodeRunStatus.Failed, Input: null, Output: null, Truncated: false, Error: "timed out", Usage: null)]);

        Assert.Null(scope.Peek("a.verdict"));
        Assert.Null(scope.ContinuedFailure);
    }

    [Fact]
    public void A_peek_at_an_output_that_was_cut_still_stops_the_block()
    {
        var spec = GraphRig.Spec("unlimited", [GraphRig.Node("start", "manual"), GraphRig.Node("a", "echo")], [GraphRig.Edge("start", "a")]);
        var run = new WorkflowRun(WorkflowRunId.Of(WorkflowSlug.From("morning-check"), 1, 1), WorkflowId.From("WF-00000000000000000000000000000001"), 1, new JsonObject { ["kind"] = "manual" }.ToJsonString(), WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, DateTimeOffset.UnixEpoch, EndedAt: null);
        var scope = new GraphNodeScope(run, spec, [new NodeRun(run.Id, NodeId.From("a"), 0, NodeRunStatus.Succeeded, Input: null, Output: "{}", Truncated: true, Error: null, Usage: null)]);

        Assert.Null(scope.Peek("a.verdict"));
        Assert.Equal("a", scope.Cut);
    }
}
