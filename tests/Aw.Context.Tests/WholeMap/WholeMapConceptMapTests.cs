using System.Globalization;
using Aw.Context.Core;
using Aw.Context.Core.Graph;
using Aw.Context.Core.WholeMap;
using Aw.Context.Tests.Concepts;

namespace Aw.Context.Tests.WholeMap;

/// <summary>An opened concept's Map tab (#4830): a ranked cut of at most 40 nodes, a quota per band, and only the edges among the kept nodes.</summary>
public sealed class WholeMapConceptMapTests
{
    private static readonly WholeMapBasis _basis = new("v7", MapCommit: null, Draft: false, DateTimeOffset.UnixEpoch, Repo: null);

    private static Kernel.Result<WholeMapView> Ask(ConceptGraph world, string tab = "map", string concept = "concept:big")
    {
        var graph = world.Build();
        var ask = new WholeMapAsk(_basis, WholeMapDetail.Auto, [], Area: null) { Concept = concept, ConceptTab = tab };
        return WholeMapBuilder.Build(ask, graph, MapAreas.Assign(graph), WholeMapRules.Default, ConceptGraph.Text);
    }

    // One concept of 120 features, 150 records and 2,100 code files: 2,370 members. Every feature has 17 or 18 code files, every record depends on one feature.
    private static ConceptGraph Big() => Sized(features: 120, records: 150, code: 2_100);

    private static ConceptGraph Sized(int features, int records, int code)
    {
        var world = new ConceptGraph().Concept("concept:big", "Big", "Lots.", "derived");
        for (var i = 0; i < features; i++)
        {
            var feature = string.Create(CultureInfo.InvariantCulture, $"feature:f{i:000}");
            _ = world.Node(feature, string.Create(CultureInfo.InvariantCulture, $"Feature {i:000}")).Member(feature, "concept:big");
        }

        for (var i = 0; i < records; i++)
        {
            var record = string.Create(CultureInfo.InvariantCulture, $"record:r{i:000}");
            _ = world.Node(record).Member(record, "concept:big").Edge(record, EdgeType.DependsOn, string.Create(CultureInfo.InvariantCulture, $"feature:f{i % features:000}"));
        }

        for (var i = 0; i < code; i++)
        {
            var file = string.Create(CultureInfo.InvariantCulture, $"code:src/C{i:0000}.cs");
            _ = world.Node(file).Edge(file, EdgeType.Implements, string.Create(CultureInfo.InvariantCulture, $"feature:f{i % features:000}"));
        }

        return world;
    }

    private static (int Why, int Product, int Code) Bands(WholeMapView view) =>
        (view.Nodes!.Count(n => n.Key.Kind is NodeKind.Record or NodeKind.Decision), view.Nodes!.Count(n => n.Key.Kind is not (NodeKind.Record or NodeKind.Decision or NodeKind.Code)), view.Nodes!.Count(n => n.Key.Kind == NodeKind.Code));

    [Fact, Trait("Lane", "unit")]
    public void Map_tab_keeps_the_top_40_of_a_big_concept_and_counts_the_whole()
    {
        var view = Ask(Big()).Value;

        Assert.Equal(40, view.Nodes!.Count);
        Assert.Equal(40, view.Counts.Nodes);
        Assert.Equal(new WholeMapConceptMap(Cap: 40, Nodes: 2_370, Edges: 2_250), view.ConceptMap);
        Assert.Null(view.ConceptList);
    }

    [Fact, Trait("Lane", "unit")]
    public void Map_tab_of_a_big_concept_gives_why_product_and_code_their_quota_not_40_features()
    {
        var view = Ask(Big()).Value;

        Assert.Equal((10, 20, 10), Bands(view));
    }

    [Fact, Trait("Lane", "unit")]
    public void Map_tab_gives_unused_room_to_the_other_bands()
    {
        var view = Ask(Sized(features: 5, records: 3, code: 100)).Value;

        Assert.Equal((3, 5, 32), Bands(view));
    }

    [Fact, Trait("Lane", "unit")]
    public void Map_tab_edges_hold_only_kept_nodes_and_every_such_edge()
    {
        var view = Ask(Big()).Value;
        var kept = view.Nodes!.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(view.Edges!);
        Assert.All(view.Edges!, e => Assert.True(kept.Contains(e.From.Value) && kept.Contains(e.To.Value)));
        Assert.Equal(view.Edges!.Count, view.Counts.Edges);
        Assert.True(view.ConceptMap!.Edges > view.Edges.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public void Map_tab_ranks_each_band_by_links_so_the_most_linked_feature_comes_first()
    {
        var world = Sized(features: 120, records: 0, code: 120).Node("code:src/Extra.cs").Edge("code:src/Extra.cs", EdgeType.Implements, "feature:f119");

        var view = Ask(world).Value;

        Assert.Equal("feature:f119", view.Nodes![0].Key.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public void Map_tab_of_a_small_concept_cuts_nothing_and_leaves_out_the_concept_node()
    {
        var view = Ask(ConceptGraph.Product(), concept: "concept:scheduling").Value;

        Assert.DoesNotContain(view.Nodes!, n => n.Key.Kind == NodeKind.Concept);
        Assert.Contains(view.Nodes!, n => n.Key.Value == "feature:shifts");
        Assert.Contains(view.Nodes!, n => n.Key.Value == "code:src/Shared.cs");
        Assert.Equal((WholeMapRules.ConceptMapCap, view.Nodes!.Count, view.Edges!.Count), (view.ConceptMap!.Cap, view.ConceptMap.Nodes, view.ConceptMap.Edges));
    }

    [Fact, Trait("Lane", "unit")]
    public void Map_tab_of_a_concept_with_no_members_is_empty_with_its_cap()
    {
        var view = Ask(new ConceptGraph().Concept("concept:none", "None", "Nothing.", "derived"), concept: "concept:none").Value;

        Assert.Empty(view.Nodes!);
        Assert.Equal(new WholeMapConceptMap(40, 0, 0), view.ConceptMap);
    }

    [Fact, Trait("Lane", "unit")]
    public void Map_tab_of_an_unknown_concept_is_200()
    {
        var unknown = Ask(ConceptGraph.Product(), concept: "concept:nope");

        Assert.Equal(ContextErrors.AreaUnknown.Code, unknown.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("all")]
    [InlineData("code")]
    [InlineData("feature")]
    [InlineData("record")]
    public void The_list_tabs_still_answer_a_list_and_no_map(string tab)
    {
        var view = Ask(ConceptGraph.Product(), tab, "concept:scheduling").Value;

        Assert.NotNull(view.ConceptList);
        Assert.Null(view.ConceptMap);
    }
}
