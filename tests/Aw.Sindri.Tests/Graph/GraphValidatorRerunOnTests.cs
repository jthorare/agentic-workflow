using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Tests.Graph.Blocks;
using static Aw.Sindri.Tests.Graph.GraphFixtures;

namespace Aw.Sindri.Tests.Graph;

/// <summary>'rerunOn' and 'rerunFrom' of an 'ask_owner' node: the answer after which serve re-runs the run from a step (#6370).</summary>
[Lane(TestLane.Unit)]
public sealed class GraphValidatorRerunOnTests
{
    private static readonly IReadOnlyDictionary<string, IGraphBlockType> _blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal)
    {
        ["ask_owner"] = new AskOwnerBlock(new BlockFakes.RecordingQuestionPort(), TimeProvider.System),
        ["for_each"] = new ForEachBlock(new DefaultForEachLimits()),
        ["collect"] = new CollectBlock(),
    };

    [Fact]
    public void A_choice_and_an_upstream_step_pass()
    {
        var result = Check(Line("revise", "plan"));

        Assert.DoesNotContain(result.Findings, static f => string.Equals(f.Field, "config.rerunOn", StringComparison.Ordinal) || string.Equals(f.Field, "config.rerunFrom", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("revise", null, "config.rerunFrom")]
    [InlineData(null, "plan", "config.rerunOn")]
    [InlineData("maybe", "plan", "config.rerunOn")]
    [InlineData("stop", "plan", "config.rerunOn")]   // the timeout 'default'
    [InlineData("revise", "after", "config.rerunFrom")]
    [InlineData("revise", "ask", "config.rerunFrom")]
    [InlineData("revise", "nowhere", "config.rerunFrom")]
    public void A_wrong_pair_is_refused_on_its_field(string? on, string? from, string field)
    {
        var result = Check(Line(on, from));

        var finding = Assert.Single(result.Findings, f => f.Field == field);
        Assert.Equal(["ask"], finding.Nodes);
        Assert.False(result.Passed);
    }

    [Theory]
    [InlineData("search")]
    [InlineData("tell")]
    public void The_question_or_the_step_inside_a_for_each_is_refused(string from)
    {
        var each = new GraphNode(NodeId.From("each"), "for_each", Title: null, new JsonObject { ["items"] = "{{search.facts}}" });
        var gather = new GraphNode(NodeId.From("gather"), "collect", Title: null, new JsonObject { ["value"] = "{{item}}" });
        var spec = Spec(
            [Trigger("daily"), Search("search"), each, Notify("tell", "x"), Ask("revise", from), gather],
            [Edge("daily", "search"), Edge("search", "each"), Edge("each", "tell"), Edge("tell", "ask"), Edge("ask", "gather", "answered")]);

        var result = Check(spec);

        _ = Assert.Single(result.Findings, static f => f.Code == "GRAPH-RERUN-001");
    }

    private static GraphValidation Check(GraphSpec spec) => Validator(blocks: _blocks).Validate(spec, GraphMode.Activate);

    private static GraphSpec Line(string? on, string? from) => Spec(
        [Trigger("daily"), Search("plan"), Ask(on, from), Notify("after", "x")],
        [Edge("daily", "plan"), Edge("plan", "ask"), Edge("ask", "after", "answered")]);

    private static GraphNode Ask(string? on, string? from)
    {
        var config = new JsonObject { ["question"] = "Build it?", ["choices"] = new JsonArray("build", "revise", "stop"), ["timeout"] = "1d", ["default"] = "stop" };
        if (on is not null)
        {
            config["rerunOn"] = on;
        }

        if (from is not null)
        {
            config["rerunFrom"] = from;
        }

        return new GraphNode(NodeId.From("ask"), "ask_owner", Title: null, config);
    }
}
