using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.ActivateWorkflow;
using Aw.Sindri.Features.ValidateWorkflow;
using Aw.Sindri.Tests.WorkflowWrites;
using static Aw.Sindri.Tests.WorkflowWrites.WorkflowWriteRig;

namespace Aw.Sindri.Tests.ActivateWorkflow;

/// <summary>A workflow that would start itself, directly or through active workflows, is refused before it runs (issue 6389).</summary>
[Lane(TestLane.Unit)]
public sealed class CallLoopTests : IDisposable
{
    private static readonly WorkflowId _otherId = WorkflowId.From("WF-00000000000000000000000000000009");
    private static readonly WorkflowSlug _other = WorkflowSlug.From("other-check");

    private readonly WorkflowWriteRig _rig = new(callBlocks: true);

    public void Dispose() => _rig.Dispose();

    private static GraphSpec Calls(string target) => new(Version: 1, Name: "Caller", Description: null, Concurrency: null, Resources: null,
        Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, []), new GraphNode(NodeId.From("call"), "run_workflow", Title: null, new JsonObject { ["workflow"] = target })],
        Edges: [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("call"))]);

    private async Task Save(WorkflowId id, WorkflowSlug slug, GraphSpec spec, bool active)
    {
        _ = (await _rig.Workflows.Create(id, slug, spec, "owner", Token)).Value;
        if (active)
        {
            _ = (await _rig.Workflows.Activate(id, 1, Token)).Value;
        }
    }

    private async Task<Result<ActivateWorkflowResponse>> Activate()
    {
        using var caller = _rig.Harness.Callers.Enter(new Aw.Sindri.Core.Commands.CallerContext(Aw.Sindri.Core.Commands.CallerClass.Human, Terminal: true, "human:cli",
            _rig.Harness.Ids.New<CommandId>(), _rig.Harness.Ids.New<CorrelationId>(), Repo: null));
        return await new ActivateWorkflowService(_rig.Workflows, _rig.Checker, _rig.Log, _rig.Harness.Callers).Handle(new ActivateWorkflowRequest(Slug, Revision: null, "human:cli"), Token);
    }

    [Fact]
    public async Task A_workflow_that_starts_itself_is_not_activated()
    {
        await Save(Id, Slug, Calls(Slug.Value), active: false);

        var result = await Activate();

        Assert.Equal(SindriErrors.GraphFindings.Code, result.Error.Code);
        Assert.Contains("GRAPH-CALL-001", result.Error.Message, StringComparison.Ordinal);
        Assert.Null((await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
    }

    [Fact]
    public async Task A_loop_through_an_active_workflow_is_not_activated_and_is_named()
    {
        await Save(_otherId, _other, Calls(Slug.Value), active: true);
        await Save(Id, Slug, Calls(_other.Value), active: false);

        var result = await Activate();

        Assert.Contains("GRAPH-CALL-001", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains($"{Slug.Value} -> {_other.Value} -> {Slug.Value}", result.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("other-check")]
    [InlineData("{{trigger.payload.next}}")]
    public async Task A_call_of_an_inactive_workflow_or_of_a_reference_is_activated(string target)
    {
        _ = await _rig.Harness.HoldLease();
        await Save(_otherId, _other, Calls(Slug.Value), active: false);
        await Save(Id, Slug, Calls(target), active: false);

        var result = await Activate();

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
    }

    [Fact]
    public void A_graph_file_that_calls_its_own_name_is_warned()
    {
        var warned = CallLoops.SameName(Calls("Caller"));
        var other = CallLoops.SameName(Calls("other-check"));

        Assert.Equal("GRAPH-CALL-002", Assert.Single(warned).Code);
        Assert.Empty(other);
    }

    [Fact]
    public async Task Validate_by_slug_reports_the_self_start()
    {
        await Save(Id, Slug, Calls(Slug.Value), active: false);

        var result = await new ValidateWorkflowService(_rig.Workflows, _rig.Checker).Handle(new ValidateWorkflowRequest(Slug, Revision: null, Spec: null), Token);

        Assert.False(result.Value.Passed);
        Assert.Null(result.Value.Hash);
        Assert.Contains(result.Value.Findings, static f => f.Code == "GRAPH-CALL-001");
    }
}
