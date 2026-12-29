using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>A 'run_agent' step's model, effort and offered agents (issue 5696): what the step names is what its agent starts with, and a step that names nothing starts as before.</summary>
[Lane(TestLane.Unit)]
public sealed class RunAgentModelTests
{
    private static readonly NodeRunAddress _address = NodeRunAddress.Of(WorkflowRunId.From("walk@1:12"), NodeId.From("check"));
    private static readonly AgentStepTarget _target = new(ItemId.From("ITM-0192f0c1a2b37c4d8e9f00112233aabb"), AgentId.From("claude-code"), "/work/web", RepoName.From("web"));

    private static JsonObject Config(params (string Field, string Value)[] more)
    {
        var config = new JsonObject { ["repo"] = "web", ["prompt"] = "check it" };
        foreach (var (field, value) in more)
        {
            config[field] = value;
        }

        return config;
    }

    private static LaunchRequest Request(JsonObject config)
    {
        var parsed = RunAgentConfig.Parse(config);
        Assert.True(parsed.IsSuccess, parsed.IsError ? parsed.Error.Message : null);
        return RunAgentLaunches.RequestFor(_address, _target, parsed.Value, "brief", []);
    }

    private static IReadOnlyList<(string Field, string Problem)> Problems(JsonObject config)
    {
        var block = new RunAgentBlock();
        return [.. block.Config.Check(config), .. block.CheckConfig(config)];
    }

    private static BlockField Field(string name) => new RunAgentBlock().Config.Fields.Single(f => string.Equals(f.Name, name, StringComparison.Ordinal));

    [Theory]
    [InlineData("opus")]
    [InlineData("a-model-of-another-computer")]
    public void The_model_a_step_names_is_the_model_its_agent_starts_with(string model)
    {
        var config = Config(("agent", "claude-code"), ("model", model));

        var request = Request(config);

        Assert.Equal(model, request.Step!.Model);
        Assert.Equal(model, request.Task!.Model);
        Assert.Empty(Problems(config));
        Assert.Equal(model, config["model"]!.GetValue<string>());
    }

    [Fact]
    public void A_step_without_a_model_starts_as_before()
    {
        var without = Request(Config());
        var empty = Request(Config(("model", string.Empty), ("effort", string.Empty)));

        Assert.All([without, empty], static request =>
        {
            Assert.Null(request.Step!.Model);
            Assert.Null(request.Task!.Model);
            Assert.Equal("claude-code", request.Agent.Value);
        });
    }

    [Theory]
    [InlineData("model", "one\ntwo")]
    [InlineData("model", "--an-option")]
    [InlineData("effort", "one\ntwo")]
    [InlineData("effort", "-x")]
    public void A_name_that_cannot_be_one_argument_is_refused_by_the_check_and_at_the_launch(string field, string name)
    {
        var config = Config(("agent", "claude-code"), (field, name));

        Assert.True(RunAgentConfig.Parse(config).IsError);
        Assert.Contains(Problems(config), p => string.Equals(p.Field, field, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_model_needs_the_agent_it_belongs_to(string? agent)
    {
        var config = Config(("model", "opus"));
        config["agent"] = agent;

        var problem = Assert.Single(Problems(config));

        Assert.Equal("model", problem.Field);
        Assert.Contains("names no agent", problem.Problem, StringComparison.Ordinal);
        Assert.True(RunAgentConfig.Parse(config).IsError);
        Assert.Empty(Problems(Config(("agent", "{{trigger.agent}}"), ("model", "opus"))));
    }

    [Fact]
    public void An_unknown_agent_stays_in_the_file_and_the_check_names_it()
    {
        var config = Config(("agent", "someone-else"));

        var problem = Assert.Single(Problems(config));

        Assert.Equal("agent", problem.Field);
        Assert.Contains("someone-else", problem.Problem, StringComparison.Ordinal);
        Assert.Equal("someone-else", config["agent"]!.GetValue<string>());
    }

    [Fact]
    public void An_empty_agent_is_no_agent_and_the_order_decides()
    {
        Assert.Empty(Problems(Config()));
        Assert.Empty(Problems(Config(("agent", string.Empty))));
        Assert.Null(RunAgentConfig.Parse(Config(("agent", string.Empty))).Value.Agent);
        Assert.Equal("claude-code", Request(Config(("agent", string.Empty))).Agent.Value);
    }

    [Fact]
    public void An_empty_agent_needs_an_agent_from_the_profile_like_an_absent_one()
    {
        var spec = GraphFixtures.Spec([GraphFixtures.Trigger("start"), new GraphNode(NodeId.From("check"), "run_agent", Title: null, Config(("agent", string.Empty)), OnFailure: null)], [GraphFixtures.Edge("start", "check")]);
        var context = new GraphValidationContext(GraphFixtures.Blocks, new GraphFixtures.RepoWorld(GraphLookup.Known), static (_, _) => null, static _ => new ConditionParse(Error: null, References: []));

        var with = new GraphValidator(context with { AgentTarget = GraphLookup.Known }).Validate(spec, GraphMode.Activate);
        var without = new GraphValidator(context with { AgentTarget = GraphLookup.Unknown }).Validate(spec, GraphMode.Activate);

        Assert.DoesNotContain(with.Findings, static f => string.Equals(f.Code, "GRAPH-AGENT-001", StringComparison.Ordinal));
        _ = Assert.Single(without.Findings, static f => string.Equals(f.Code, "GRAPH-AGENT-001", StringComparison.Ordinal));
    }

    [Fact]
    public void The_agents_are_offered_and_not_locked()
    {
        var agent = Field("agent");

        Assert.Null(agent.Choices);
        Assert.Equal(
            [new BlockChoice(string.Empty, "The order decides"), new("claude-code", "Claude Code"), new("codex", "Codex"), new("cursor", "Cursor"), new("antigravity", "Antigravity")],
            agent.Presets);
    }

    [Fact]
    public void The_effort_is_kept_and_its_caption_says_it_does_nothing_yet()
    {
        var config = Config(("effort", "high"));

        Assert.Empty(Problems(config));
        Assert.Equal("high", RunAgentConfig.Parse(config).Value.Effort);
        Assert.Equal("Effort (does nothing yet)", Field("effort").Caption);
        Assert.True(Field("effort").Advanced);
    }
}
