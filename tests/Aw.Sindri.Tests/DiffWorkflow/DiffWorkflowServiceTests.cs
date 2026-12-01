using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.DiffWorkflow;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.DiffWorkflow;

/// <summary>'sindri wf diff': what changes between two saved revisions of a workflow (#2977).</summary>
[Lane(TestLane.Unit)]
public sealed class DiffWorkflowServiceTests
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");

    private readonly InMemoryWorkflowStore _workflows = new(new FakeTimeProvider());
    private readonly DiffWorkflowService _service;

    public DiffWorkflowServiceTests() => _service = new DiffWorkflowService(_workflows, new Catalog(new ManualBlock(), new ScheduleBlock()));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_saved_revisions_give_what_the_second_adds_over_the_first()
    {
        await Seed();

        var result = await _service.Handle(new DiffWorkflowRequest(_slug, From: 1, To: 2), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal((_slug, 1, 2), (result.Value.Slug, result.Value.From, result.Value.To));
        Assert.Equal("tick", Assert.Single(result.Value.Diff.NodesAdded).Id.Value);
        Assert.Equal("tick", Assert.Single(result.Value.Diff.EdgesAdded).From.Value);
    }

    [Fact]
    public async Task The_same_two_revisions_the_other_way_round_give_what_the_second_removes()
    {
        await Seed();

        var result = await _service.Handle(new DiffWorkflowRequest(_slug, From: 2, To: 1), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal("tick", Assert.Single(result.Value.Diff.NodesRemoved).Id.Value);
        Assert.Empty(result.Value.Diff.NodesAdded);
    }

    [Fact]
    public async Task A_revision_against_itself_has_no_difference()
    {
        await Seed();

        var result = await _service.Handle(new DiffWorkflowRequest(_slug, From: 2, To: 2), Token);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Diff.IsEmpty);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 3)]
    [InlineData(3, 1)]
    public async Task A_revision_the_workflow_does_not_have_is_not_found_and_names_the_newest(int from, int to)
    {
        await Seed();

        var result = await _service.Handle(new DiffWorkflowRequest(_slug, from, to), Token);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.GraphNotFound.Code, result.Error.Code);
        Assert.Contains("(its newest is 2)", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains((from is 0 or 3 ? from : to).ToString(CultureInfo.InvariantCulture), result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_slug_is_not_found()
    {
        var result = await _service.Handle(new DiffWorkflowRequest(WorkflowSlug.From("nope"), From: 1, To: 2), Token);

        Assert.Equal(SindriErrors.GraphNotFound.Code, result.Error.Code);
    }

    // revision 1: the manual start; revision 2 adds a schedule step 'tick' wired to it
    private async Task Seed()
    {
        var start = new GraphNode(NodeId.From("start"), "manual", Title: null, []);
        _ = (await _workflows.Create(_id, _slug, Spec([start]), "owner", Token)).Value;
        var tick = new GraphNode(NodeId.From("tick"), "schedule", "Every morning", []);
        _ = (await _workflows.Save(_id, 1, Spec([start, tick], new GraphEdge(tick.Id, Output: null, start.Id)), "session:s1", Token)).Value;
    }

    private static GraphSpec Spec(GraphNode[] nodes, params GraphEdge[] edges) =>
        new(Version: 1, "Morning check", Description: null, Concurrency: null, Resources: null, nodes, edges);

    private sealed class Catalog(params IGraphBlockType[] blocks) : IGraphBlockCatalog
    {
        public IReadOnlyDictionary<string, IGraphBlockType> Types { get; } = blocks.ToDictionary(static b => b.Type, StringComparer.Ordinal);
    }
}
