using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.GetWorkflow;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph.Blocks;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.GetWorkflow;

/// <summary>GET /sindri/workflows/{slug} names the exits of a step that has more than one, so the editor can ask which one a connection leaves by (#5843).</summary>
[Lane(TestLane.Unit)]
public sealed class GetWorkflowExitsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_a_step_with_more_than_one_exit_carries_them()
    {
        var clock = new FakeTimeProvider();
        var workflows = new InMemoryWorkflowStore(clock);
        var catalog = GraphBlockRegistry.Standard(new BlockFakes.RecordingNotifyPort(), new BlockFakes.ScriptedModelPort("{}"));
        var slug = WorkflowSlug.From("flagged");
        var spec = new GraphSpec(Version: 1, "Flagged", Description: null, Concurrency: null, Resources: null,
            Nodes:
            [
                new GraphNode(NodeId.From("start"), "manual", Title: null, []),
                new GraphNode(NodeId.From("gate"), "condition", Title: null, new JsonObject { ["when"] = "start.payload" }),
            ],
            Edges: []);
        _ = (await workflows.Create(WorkflowId.From("WF-00000000000000000000000000000001"), slug, spec, "owner", Token)).Value;

        var shown = await new GetWorkflowService(workflows, catalog, clock, new InMemoryWorkflowRunStore(clock)).Handle(new GetWorkflowRequest(slug), Token);

        var summaries = shown.Value.Summaries!;
        Assert.Equal(["true", "false"], summaries.Single(static s => s.Node == "gate").Exits!, StringComparer.Ordinal);
        Assert.Null(summaries.Single(static s => s.Node == "start").Exits);
    }
}
