using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Testing.Skills;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>The 'run_skill' block (#4915): its config is checked against the loaded skill blocks (the id, the required inputs, a bounded timeout), and its edges leave by the block's outcomes.</summary>
[Lane(TestLane.Unit)]
public sealed class RunSkillBlockValidationTests
{
    private static readonly SkillBlocksStub _skills = new(SkillFixtures.Review, SkillFixtures.OfficeHours, SkillFixtures.BugFixOrchestrator);
    private static readonly RunSkillBlock _block = new(_skills);

    private static JsonObject Config(string json) => JsonNode.Parse(json)!.AsObject();

    private static IReadOnlyList<(string Field, string Problem)> Problems(string json) => [.. _block.Config.Check(Config(json)), .. _block.CheckConfig(Config(json))];

    [Fact]
    public void The_example_and_a_full_config_have_no_problems()
    {
        Assert.Empty(Problems(_block.Example));
        Assert.Empty(Problems("""{"skill":"bug-fix-orchestrator","repo":"api","inputs":{"bug":"{{trigger.issue}}"},"timeout":"48h","agent":"codex","connections":["linear"]}"""));
        Assert.Empty(Problems("""{"skill":"review","repo":"web","inputs":{"pr":"42"},"timeout":"2h","agent":"antigravity"}"""));
        Assert.Empty(Problems("""{"skill":"review","repo":"web","inputs":{"pr":"42"},"timeout":"2h","agent":"agy"}"""));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("2", false)]
    [InlineData("\"1\"", false)]
    public void Report_version_one_is_the_only_one_a_node_may_name(string version, bool allowed)
    {
        var problems = Problems($$"""{"skill":"review","repo":"web","inputs":{"pr":"1"},"timeout":"2h","reportVersion":{{version}}}""");

        Assert.Equal(allowed, problems.Count == 0);
    }

    [Fact]
    public void A_camel_case_skill_name_is_refused_with_its_kebab_case_block_id()
    {
        var (_, problem) = Assert.Single(Problems("""{"skill":"officeHours","repo":"web","inputs":{"idea":"x"},"timeout":"2h"}"""), p => p.Field == "skill");

        Assert.Contains("'office-hours'", problem, StringComparison.Ordinal);
        Assert.Contains("kebab-case", problem, StringComparison.Ordinal);
        Assert.Contains("'bug-fix-orchestrator'", Assert.Single(Problems("""{"skill":"bugFixOrchestrator","repo":"web","timeout":"2h"}"""), p => p.Field == "skill").Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_skill_is_refused_with_the_loaded_ids()
    {
        var (_, problem) = Assert.Single(Problems("""{"skill":"deploy","repo":"web","timeout":"2h"}"""), p => p.Field == "skill");

        Assert.Contains("bug-fix-orchestrator, office-hours, review", problem, StringComparison.Ordinal);
        Assert.Contains("AW_SINDRI_SKILLS_DIR", Assert.Single(new RunSkillBlock(new SkillBlocksStub()).CheckConfig(Config(_block.Example)), p => p.Field == "skill").Problem, StringComparison.Ordinal);
        Assert.Contains("reference", Assert.Single(Problems("""{"skill":"{{trigger.skill}}","repo":"web","timeout":"2h"}"""), p => p.Field == "skill").Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_required_input_or_an_unknown_one_is_refused_by_name()
    {
        var (_, missing) = Assert.Single(Problems("""{"skill":"review","repo":"web","timeout":"2h"}"""), p => p.Field == "inputs");
        var (_, blank) = Assert.Single(Problems("""{"skill":"review","repo":"web","inputs":{"pr":" "},"timeout":"2h"}"""), p => p.Field == "inputs");
        var unknown = Problems("""{"skill":"review","repo":"web","inputs":{"pr":"42","depth":"deep"},"timeout":"2h"}""");
        var notText = Problems("""{"skill":"review","repo":"web","inputs":{"pr":42},"timeout":"2h"}""");

        Assert.Contains("'pr'", missing, StringComparison.Ordinal);
        Assert.Contains("'pr'", blank, StringComparison.Ordinal);
        Assert.Contains(unknown, p => p.Field == "inputs" && p.Problem.Contains("'depth'", StringComparison.Ordinal));
        Assert.Contains(notText, p => p.Field == "inputs" && p.Problem.Contains("must be text", StringComparison.Ordinal));
    }

    [Fact]
    public void A_closed_input_takes_only_its_values_unless_it_is_a_reference()
    {
        var block = new RunSkillBlock(new SkillBlocksStub(SkillFixtures.Autoplan));

        Assert.Contains(block.CheckConfig(Config("""{"skill":"autoplan","repo":"web","inputs":{"plan":"/p","mode":"fast"},"timeout":"2h"}""")), p => p.Field == "inputs");
        Assert.Empty(block.CheckConfig(Config("""{"skill":"autoplan","repo":"web","inputs":{"plan":"/p","mode":"growth"},"timeout":"2h"}""")));
        Assert.Empty(block.CheckConfig(Config("""{"skill":"autoplan","repo":"web","inputs":{"plan":"/p","mode":"{{trigger.mode}}"},"timeout":"2h"}""")));
    }

    [Theory]
    [InlineData("""{"skill":"review","repo":"web","inputs":{"pr":"1"}}""", "is required")]
    [InlineData("""{"skill":"review","repo":"web","inputs":{"pr":"1"},"timeout":"49h"}""", "longer than 48h")]
    [InlineData("""{"skill":"review","repo":"web","inputs":{"pr":"1"},"timeout":"3d"}""", "longer than 48h")]
    [InlineData("""{"skill":"review","repo":"web","inputs":{"pr":"1"},"timeout":"soon"}""", "whole number")]
    [InlineData("""{"skill":"review","repo":"web","inputs":{"pr":"1"},"timeout":"{{trigger.timeout}}"}""", "reference")]
    public void The_timeout_is_required_literal_and_at_most_48h(string json, string said) =>
        Assert.Contains(Problems(json), p => p.Field == "timeout" && p.Problem.Contains(said, StringComparison.Ordinal));

    [Fact]
    public void An_agent_without_a_skill_invocation_form_is_refused() =>
        Assert.Contains(Problems("""{"skill":"review","repo":"web","inputs":{"pr":"1"},"timeout":"2h","agent":"cursor"}"""), p => p.Field == "agent");

    [Fact]
    public void The_block_hands_on_the_skill_outputs_and_leaves_by_out_and_each_outcome()
    {
        var review = _block.OutputsFor(Config("""{"skill":"review"}"""));
        var bug = _block.OutputsFor(Config("""{"skill":"bug-fix-orchestrator"}"""));
        var office = _block.OutputsFor(Config("""{"skill":"office-hours"}"""));

        Assert.Equal(["out", "pass", "needsChanges"], review.BranchNames);
        Assert.Equal(["out", "resolved", "partial", "unresolved"], bug.BranchNames);
        Assert.Equal(["out", "done"], office.BranchNames);
        Assert.Equal("string?", review.Fields["findings"]);
        Assert.Equal(["branch", "commit", "outcome", "pr", "resolution", "sessionId", "status", "usage"], bug.Fields.Keys.Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public void The_validator_refuses_an_edge_on_an_outcome_the_block_does_not_have_and_passes_its_own()
    {
        var spec = GraphFixtures.Spec(
            [
                GraphFixtures.Trigger("daily"),
                Node("check", """{"skill":"review","repo":"web","inputs":{"pr":"42"},"timeout":"2h"}"""),
                GraphFixtures.Notify("ok", "passed"),
                GraphFixtures.Notify("fix", "{{check.findings}}"),
                GraphFixtures.Notify("tell", "{{check.outcome}}"),
            ],
            [Edge("daily", output: null, "check"), Edge("check", "pass", "ok"), Edge("check", "NEEDS_CHANGES", "fix"), Edge("check", output: null, "tell")]);

        var findings = Validator().Validate(spec, GraphMode.Activate).Findings;

        var edge = Assert.Single(findings, f => f.Code == "GRAPH-EDGE-002");
        Assert.Contains("'NEEDS_CHANGES'", edge.Message, StringComparison.Ordinal);
        Assert.Contains("needsChanges", edge.Fix, StringComparison.Ordinal);
        _ = Assert.Single(findings);
    }

    [Fact]
    public void The_validator_says_which_config_field_is_wrong_and_checks_the_repo()
    {
        var spec = GraphFixtures.Spec([GraphFixtures.Trigger("daily"), Node("check", """{"skill":"officeHours","repo":"nowhere","timeout":"72h"}""")], [Edge("daily", output: null, "check")]);

        var findings = Validator(new NoRepos()).Validate(spec, GraphMode.Activate).Findings;

        Assert.Contains(findings, f => f.Code == "GRAPH-CONFIG-001" && f.Field == "config.skill");
        Assert.Contains(findings, f => f.Code == "GRAPH-CONFIG-001" && f.Field == "config.timeout");
        Assert.Contains(findings, f => f.Code == "GRAPH-REPO-001" && f.Field == "config.repo");
    }

    [Fact]
    public void The_config_reads_into_its_parts()
    {
        var config = RunSkillConfig.Parse(Config("""{"skill":"review","repo":"web","inputs":{"pr":"42"},"agent":"codex","timeout":"90m","connections":["linear"]}"""));

        Assert.True(config.IsSuccess, config.IsError ? config.Error.Message : null);
        Assert.Equal(("review", "web", "codex"), (config.Value.Skill, config.Value.Repo, config.Value.Agent));
        Assert.Equal("42", config.Value.Inputs["pr"]);
        Assert.Equal(TimeSpan.FromMinutes(90), config.Value.Timeout);
        Assert.Equal(["linear"], config.Value.Connections);
        Assert.True(RunSkillConfig.Parse(Config("""{"skill":"review","repo":"web","timeout":"49h"}""")).IsError);
        Assert.Equal("bug-fix-orchestrator", RunSkillConfig.Kebab("bugFixOrchestrator"));
    }

    [Theory]
    [InlineData("antigravity", "antigravity")]
    [InlineData("agy", "antigravity")]
    public void Antigravity_and_agy_parse_and_normalize_to_antigravity(string written, string expected)
    {
        var config = RunSkillConfig.Parse(Config($$"""{"skill":"review","repo":"web","inputs":{"pr":"42"},"agent":"{{written}}","timeout":"2h"}"""));

        Assert.True(config.IsSuccess, config.IsError ? config.Error.Message : null);
        Assert.Equal(expected, config.Value.Agent);
    }

    [Fact]
    public async Task The_standard_registry_list_has_the_block_and_executing_it_as_a_plain_block_fails()
    {
        var block = Assert.IsType<RunSkillBlock>(Assert.Single(GraphBlockRegistry.RunSkillBlocks(_skills)));

        var result = await block.Execute(BlockFakes.Context(Config(block.Example)), TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal("Run skill review", block.Summarize(Config(block.Example)).Text);
    }

    private static GraphValidator Validator(IGraphWorld? world = null) =>
        GraphFixtures.Validator(world, blocks: new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal) { ["run_skill"] = _block });

    private static GraphNode Node(string id, string config) => new(NodeId.From(id), "run_skill", Title: null, Config(config));

    private static GraphEdge Edge(string from, string? output, string to) => new(NodeId.From(from), output, NodeId.From(to));

    private sealed class NoRepos : IGraphWorld
    {
        public GraphLookup Repo(string name) => GraphLookup.Unknown;

        public GraphLookup Connection(string name) => GraphLookup.Known;

        public GraphLookup Memory(string name) => GraphLookup.Known;
    }
}
