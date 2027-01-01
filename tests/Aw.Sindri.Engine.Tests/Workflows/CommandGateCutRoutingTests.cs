using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Where a cut 'command_gate' step goes (issue 6979): by its 'failed' edge when the graph has one, and else it fails the run as it did.</summary>
[Lane(TestLane.Unit)]
public sealed class CommandGateCutRoutingTests
{
    private static readonly GraphNode _gate = new(NodeId.From("gate"), "command_gate", Title: null, [], OnFailure: null);

    private static readonly GraphNode _next = new(NodeId.From("next"), "echo", Title: null, [], OnFailure: null);

    private static GraphSpec Leaving(params string[] outputs) =>
        new(Version: 1, "Cut", Description: null, "unlimited", Resources: null, [_gate, _next], [.. outputs.Select(static o => new GraphEdge(_gate.Id, o, _next.Id))]);

    [Theory]
    [InlineData]
    [InlineData("succeeded")]
    [InlineData("refused")]
    public void A_cut_step_without_a_failed_edge_is_a_failed_step(params string[] outputs)
    {
        var routed = GraphWalkRules.Routed(Leaving(outputs), _gate, CommandGateCut.Outcome());

        Assert.Equal(NodeRunStatus.Failed, routed.Status);
        Assert.Empty(routed.Taken);
        Assert.Contains("may still be running", routed.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cut_step_with_a_failed_edge_leaves_by_it()
    {
        var routed = GraphWalkRules.Routed(Leaving("succeeded", "failed"), _gate, CommandGateCut.Outcome());

        Assert.Equal(NodeRunStatus.Succeeded, routed.Status);
        Assert.Equal(["failed"], routed.Taken);
    }

    [Fact]
    public void A_command_that_failed_by_itself_needs_no_failed_edge()
    {
        var failed = new GraphBlockOutcome(NodeRunStatus.Succeeded, Input: null, """{"exitCode":1,"interrupted":false}""", ["failed"], Error: null);

        Assert.Same(failed, GraphWalkRules.Routed(Leaving(), _gate, failed));
    }
}
