using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using static Aw.Sindri.Tests.Graph.GraphFixtures;

namespace Aw.Sindri.Tests.Graph;

/// <summary>Two graphs that passed 'wf validate' and then failed every run (#5593, #5607).</summary>
[Lane(TestLane.Unit)]
public sealed class GraphValidatorRunTimeRefusalTests
{
    private const string ContinuedCode = "GRAPH-REF-006";

    private static GraphNode Skill(string pr) => new(NodeId.From("review"), "run_skill", Title: null, new JsonObject { ["repo"] = "aw", ["inputs"] = new JsonObject { ["pr"] = pr } });

    private static GraphValidation Validate(string pr) =>
        Validator(blocks: new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal) { ["run_skill"] = GraphFixtures.Blocks["run_agent"] })
            .Validate(Spec([Trigger("daily"), Agent("agent", "aw"), Skill(pr)], [Edge("daily", "agent"), Edge("agent", "review")]), GraphMode.Activate);

    [Theory]
    [InlineData("continue", 1)]
    [InlineData("stop", 0)]
    public void Reading_a_node_that_continues_on_failure_is_a_warning(string onFailure, int expected)
    {
        var spec = Spec([Trigger("daily"), Agent("agent", "aw") with { OnFailure = onFailure }, Notify("tell", "{{agent.drifted}}")], [Edge("daily", "agent"), Edge("agent", "tell")]);

        var result = Validator().Validate(spec, GraphMode.Activate);

        var found = result.Findings.Where(static f => f.Code == ContinuedCode).ToList();
        Assert.Equal(expected, found.Count);
        Assert.All(found, static f => Assert.Equal((GraphSeverity.Warning, "tell", "config.body"), (f.Severity, f.Nodes[0], f.Field)));
        Assert.True(result.Passed);
    }

    [Fact]
    public void A_skill_input_that_is_only_a_reference_to_a_value_that_is_not_text_is_refused()
    {
        var finding = Assert.Single(Validate("{{agent.drifted}}").Findings, static f => f.Code == "GRAPH-REF-005");

        Assert.Equal(["review"], finding.Nodes);
        Assert.Equal("config.inputs.pr", finding.Field);
        Assert.Contains("takes string", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_reference_inside_text_is_text() =>
        Assert.DoesNotContain(Validate("PR {{agent.drifted}}").Findings, static f => f.Code == "GRAPH-REF-005");
}
