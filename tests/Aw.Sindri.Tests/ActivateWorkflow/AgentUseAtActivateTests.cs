using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.ActivateWorkflow;
using Aw.Sindri.Features.ValidateWorkflow;
using Aw.Sindri.Host;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Graph.Blocks;
using Aw.Sindri.Tests.WorkflowWrites;
using static Aw.Sindri.Tests.Graph.GraphFixtures;
using static Aw.Sindri.Tests.WorkflowWrites.WorkflowWriteRig;

namespace Aw.Sindri.Tests.ActivateWorkflow;

/// <summary>
/// A step with no 'agent' takes the first of the agreed order, so it is valid as it is (L21). A step that names an agent outside the profile's 'workflow.agent.use' fails at launch,
/// so activate and 'wf validate --slug' refuse it first. The validator is the one ProfileWorkflowChecker builds from the profile.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class AgentUseAtActivateTests : IDisposable
{
    private readonly WorkflowWriteRig _rig = new(realBlocks: true);

    public void Dispose() => _rig.Dispose();

    private static GraphSpec AgentGraph(string? agent)
    {
        var config = new JsonObject { ["repo"] = "web", ["prompt"] = "check" };
        if (agent is not null)
        {
            config["agent"] = agent;
        }

        return Spec([Trigger("daily"), new GraphNode(NodeId.From("a"), "run_agent", Title: null, config)], [Edge("daily", "a")]);
    }

    private static ProfileWorkflowChecker Checker(string? use = null)
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/home/web")],
            Workflow: use is null ? null : new WorkflowSettings(Agent: new WorkflowAgentSettings { Use = use }));
        var profiles = new InMemoryProfiles { Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml") };
        return new ProfileWorkflowChecker(profiles, GraphBlockRegistry.Standard(new BlockFakes.RecordingNotifyPort(), new BlockFakes.ScriptedModelPort("{}")));
    }

    private async Task<int> StoreRevision(GraphSpec spec)
    {
        await _rig.Seed();
        return (await _rig.Workflows.Save(Id, 1, spec, "owner", Token)).Value.Revision;
    }

    [Fact]
    public async Task Activate_refuses_a_node_that_names_an_agent_this_computer_may_not_use()
    {
        var revision = await StoreRevision(AgentGraph("codex"));
        var service = new ActivateWorkflowService(_rig.Workflows, Checker("claude-code"), _rig.Log, _rig.Harness.Callers);

        var result = await service.Handle(new ActivateWorkflowRequest(Slug, revision, "owner"), Token);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.GraphFindings.Code, result.Error.Code);
        Assert.Contains("'a'", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("workflow.agent.use", result.Error.Message, StringComparison.Ordinal);
        Assert.Null((await _rig.Workflows.Get(Id, Token)).Value.ActiveRevision);
    }

    [Fact]
    public async Task Validate_by_slug_reports_the_same_blocking_finding()
    {
        var revision = await StoreRevision(AgentGraph("codex"));
        var service = new ValidateWorkflowService(_rig.Workflows, Checker("claude-code"));

        var result = await service.Handle(new ValidateWorkflowRequest(Slug, revision, Spec: null), Token);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.Passed);
        var finding = Assert.Single(result.Value.Findings, static f => f.Severity == "error");
        Assert.Contains("a", finding.Nodes, StringComparer.Ordinal);
        Assert.Contains("workflow.agent.use", finding.Fix, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("codex", null)]
    [InlineData("codex", "claude-code, codex")]
    [InlineData("agy", "antigravity")]
    [InlineData("{{trigger.weekday}}", "claude-code")]
    [InlineData(null, null)]
    [InlineData(null, "claude-code")]
    public async Task Activate_passes_when_the_node_names_an_allowed_agent_or_none(string? agent, string? use)
    {
        var revision = await StoreRevision(AgentGraph(agent));
        var service = new ActivateWorkflowService(_rig.Workflows, Checker(use), _rig.Log, _rig.Harness.Callers);

        var result = await service.Handle(new ActivateWorkflowRequest(Slug, revision, "owner"), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
    }
}
