using Aw.Sindri.Client;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Host;
using Aw.Sindri.Testing.Boards;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'linear_move_state' block over the in-memory port (boards spec REQ-9, REQ-10): its config and outputs, what a failed step leaves for a re-run, a test run, and who may start a draft.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearMoveStateBlockTests
{
    private static readonly WorkflowRunId _run = BlockFakes.Context([]).RunId;

    private readonly FakeLinearStatePort _port = new FakeLinearStatePort().Bind(_run);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject To(string state) => new() { ["state"] = state };

    [Fact]
    public async Task A_move_hands_on_the_issue_the_state_and_what_it_saw()
    {
        var result = await new LinearMoveStateBlock(_port).Execute(BlockFakes.Context(To("  In Review  ")), Token);

        var outputs = result.Value.Outputs;
        Assert.Equal(("ENG-12", "In Review", true, "state:In Review"), (outputs["issueKey"]?.GetValue<string>(), outputs["state"]?.GetValue<string>(), outputs["moved"]?.GetValue<bool>(), outputs["seenStateId"]?.GetValue<string>()));
        Assert.Equal(new LinearStateMove(_run, NodeId.From("n1"), Item: 0, "In Review"), Assert.Single(_port.Asked));
    }

    [Fact]
    public async Task A_step_in_a_loop_asks_for_its_own_item()
    {
        _ = await new LinearMoveStateBlock(_port).Execute(BlockFakes.Context(To("Done")) with { Item = 3 }, Token);

        Assert.Equal(3, Assert.Single(_port.Asked).Item);
    }

    [Fact]
    public async Task A_conflict_leaves_what_it_saw_on_the_failed_step_and_a_refusal_that_saw_nothing_leaves_nothing()
    {
        var block = new LinearMoveStateBlock(_port);
        var (conflicted, refused) = (BlockFakes.Context(To("In Review")), BlockFakes.Context(To("Shipped")));

        var unknown = await block.Execute(refused, Token);
        _port.InLinear = "Done";
        var conflict = await block.Execute(conflicted, Token);

        Assert.Equal((SindriErrors.GraphBlockFailed.Code, SindriErrors.GraphBlockFailed.Code), (unknown.Error.Code, conflict.Error.Code));
        Assert.Null(refused.FailureOutput);
        Assert.Equal("""{"issueKey":"ENG-12","seenStateId":"state:Done"}""", conflicted.FailureOutput?.ToJsonString());
    }

    [Fact]
    public async Task An_empty_state_is_refused_before_the_port_is_asked()
    {
        var refused = await new LinearMoveStateBlock(_port).Execute(BlockFakes.Context(To("  ")), Token);

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, refused.Error.Code);
        Assert.Empty(_port.Asked);
    }

    /// <summary>The step can't name an issue: that would move one whose card nobody checked.</summary>
    [Fact]
    public void The_config_has_the_state_only_and_the_example_fits_it()
    {
        var block = new LinearMoveStateBlock(_port);

        var field = Assert.Single(block.Config.Fields);
        Assert.Equal(("state", true), (field.Name, field.Required));
        Assert.Equal(["In Progress", "In Review", "Done"], (field.Presets ?? []).Select(static p => p.Value), StringComparer.Ordinal);
        Assert.Empty(block.Config.Check(JsonNode.Parse(block.Example)?.AsObject() ?? []));
    }

    [Fact]
    public async Task A_test_run_records_the_move_and_asks_nothing_of_the_live_port()
    {
        var lines = GraphTestRecorder.Begin();
        try
        {
            var result = await new LinearMoveStateBlock(GraphFence.LinearState(_port)).Execute(BlockFakes.Context(To("Done")), Token);

            Assert.Equal("Done", result.Value.Outputs["state"]?.GetValue<string>());
            Assert.Equal("would have: move the card's Linear issue to 'Done'", Assert.Single(lines));
            Assert.Empty(_port.Asked);
        }
        finally
        {
            GraphTestRecorder.End();
        }
    }

    [Fact]
    public async Task The_fence_passes_a_live_runs_move_to_the_live_port()
    {
        _ = (await new LinearMoveStateBlock(GraphFence.LinearState(_port)).Execute(BlockFakes.Context(To("Done")), Token)).Value;

        Assert.Equal(1, _port.Sent);
    }

    /// <summary>A session may write a draft; running it would move an issue as the workflow, past the session's own Linear write grant.</summary>
    [Theory]
    [InlineData(CallerClass.Session, true, false)]
    [InlineData(CallerClass.Service, true, true)]
    [InlineData(CallerClass.Session, false, false)]
    [InlineData(CallerClass.Human, true, false)]
    public void Only_a_service_is_refused_from_starting_a_draft_that_moves_a_linear_issue(CallerClass caller, bool draft, bool refused)
    {
        var spec = new GraphSpec(Version: 1, "Move", Description: null, "unlimited", Resources: null,
            [new GraphNode(NodeId.From("start"), "manual", Title: null, [], OnFailure: null), new GraphNode(NodeId.From("move"), LinearMoveStateBlock.TypeName, Title: null, To("Done"), OnFailure: null)],
            [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("move"))]);

        Assert.Equal(refused, RunSkillStartGuard.Refusal(spec, caller, draft, static _ => false) is not null);
    }

    [Fact]
    public void CheckConfig_rejects_empty_literal_state_and_allows_template_references()
    {
        var blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal) { [LinearMoveStateBlock.TypeName] = new LinearMoveStateBlock(_port) };
        var validator = GraphFixtures.Validator(blocks: blocks);
        var emptySpec = new GraphSpec(Version: 1, "Empty", Description: null, "unlimited", Resources: null,
            [new GraphNode(NodeId.From("start"), "manual", Title: null, []), new GraphNode(NodeId.From("move"), LinearMoveStateBlock.TypeName, Title: null, To("   "))],
            [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("move"))]);
        var refSpec = new GraphSpec(Version: 1, "Template", Description: null, "unlimited", Resources: null,
            [new GraphNode(NodeId.From("start"), "manual", Title: null, []), new GraphNode(NodeId.From("move"), LinearMoveStateBlock.TypeName, Title: null, To("{{trigger.payload.state}}"))],
            [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("move"))]);

        var emptyFindings = validator.Validate(emptySpec, GraphMode.Activate).Findings;
        var refFindings = validator.Validate(refSpec, GraphMode.Activate).Findings;

        Assert.Contains(emptyFindings, static f => f.Code == "GRAPH-CONFIG-001" && f.Field == "config.state");
        Assert.DoesNotContain(refFindings, static f => f.Code == "GRAPH-CONFIG-001" && f.Field == "config.state");
    }

    [Fact]
    public async Task FencedRegistry_in_host_composition_fences_linear_move_state_during_test_runs()
    {
        var spy = new FakeLinearStatePort().Bind(_run);
        var services = Composition.Compose(new ServiceCollection(), static _ => null, new FakeTimeProvider());
        _ = services.Replace(ServiceDescriptor.Singleton<ILinearStatePort>(spy));
        await using var provider = services.BuildServiceProvider();
        var block = Assert.IsType<LinearMoveStateBlock>(provider.GetRequiredService<GraphBlockRegistry>().Find(LinearMoveStateBlock.TypeName));

        var lines = GraphTestRecorder.Begin();
        try
        {
            var result = await block.Execute(BlockFakes.Context(To("In Review")), Token);

            Assert.True(result.IsSuccess);
            Assert.Equal("would have: move the card's Linear issue to 'In Review'", Assert.Single(lines));
            Assert.Empty(spy.Asked);
        }
        finally
        {
            GraphTestRecorder.End();
        }
    }
}
