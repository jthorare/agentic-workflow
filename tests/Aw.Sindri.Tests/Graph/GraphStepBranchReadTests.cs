using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Validation;
using static Aw.Sindri.Tests.Graph.GraphFixtures;

namespace Aw.Sindri.Tests.Graph;

/// <summary>
/// The 'from' of an 'open_draft_pr' node (issue 6266) names a step by its id, not by a reference, so the reference checks never saw it. Validation refuses the shapes that could only fail at run
/// time, or that would send a branch whose step has not finished.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class GraphStepBranchReadTests
{
    private static readonly IReadOnlyDictionary<string, IGraphBlockType> _blocks = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal)
    {
        ["for_each"] = new ForEachBlock(new DefaultForEachLimits()),
        ["collect"] = new CollectBlock(),
        [OpenDraftPrBlock.TypeName] = new OpenDraftPrBlock(new NoPulls()),
    };

    private static GraphNode Agent(string id) => new(NodeId.From(id), "run_agent", Title: null, new JsonObject { ["prompt"] = "Do it" });

    private static GraphNode Publish(string id, string from) =>
        new(NodeId.From(id), OpenDraftPrBlock.TypeName, Title: null, new JsonObject { ["from"] = from, ["card"] = "crd_1", ["title"] = "Fix" });

    private static GraphNode Each(string id) => new(NodeId.From(id), "for_each", Title: null, new JsonObject { ["items"] = "{{src.facts}}" });

    private static GraphNode Gather(string id) => new(NodeId.From(id), "collect", Title: null, new JsonObject { ["value"] = "{{item}}" });

    private static IEnumerable<GraphFinding> OnFrom(GraphSpec spec) =>
        Validator(blocks: _blocks).Validate(spec, GraphMode.Activate).Findings.Where(static f => string.Equals(f.Field, "config.from", StringComparison.Ordinal));

    [Fact]
    public void A_step_that_runs_before_the_node_passes()
    {
        var spec = Spec([Trigger("daily"), Agent("build"), Publish("publish", "build")], [Edge("daily", "build"), Edge("build", "publish")]);

        Assert.Empty(OnFrom(spec));
    }

    [Fact]
    public void A_step_that_is_not_upstream_is_refused()
    {
        // daily -> publish, daily -> build: 'build' may still be running, or not have started, when 'publish' runs
        var spec = Spec([Trigger("daily"), Agent("build"), Publish("publish", "build")], [Edge("daily", "build"), Edge("daily", "publish")]);

        var refused = Assert.Single(OnFrom(spec));
        Assert.Equal("GRAPH-REF-001", refused.Code);
        Assert.Equal(["publish"], refused.Nodes);
        Assert.Contains("not upstream", refused.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_that_does_not_exist_is_refused()
    {
        var spec = Spec([Trigger("daily"), Publish("publish", "build")], [Edge("daily", "publish")]);

        Assert.Equal("GRAPH-REF-003", Assert.Single(OnFrom(spec)).Code);
    }

    [Fact]
    public void A_step_that_is_not_an_agent_step_is_refused()
    {
        var spec = Spec([Trigger("daily"), Search("build"), Publish("publish", "build")], [Edge("daily", "build"), Edge("build", "publish")]);

        var refused = Assert.Single(OnFrom(spec));
        Assert.Equal("GRAPH-REF-002", refused.Code);
        Assert.Contains("no branch", refused.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_inside_a_for_each_is_refused_from_after_its_collect_and_passes_in_the_same_body()
    {
        GraphNode[] nodes = [Trigger("daily"), Search("src"), Each("each"), Agent("build"), Publish("inside", "build"), Gather("gather"), Publish("after", "build")];
        var spec = Spec(nodes, [Edge("daily", "src"), Edge("src", "each"), Edge("each", "build"), Edge("build", "inside"), Edge("inside", "gather"), Edge("gather", "after")]);

        var refused = Assert.Single(OnFrom(spec));
        Assert.Equal("GRAPH-REF-001", refused.Code);
        Assert.Equal(["after"], refused.Nodes);
        Assert.Contains("for_each", refused.ToString(), StringComparison.Ordinal);
    }

    private sealed class NoPulls : IDraftPullPort
    {
        public ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
