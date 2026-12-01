using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>An opened concept's map canvas (#4830): Why | Product | Code bands, by the kinds the server sends. The area canvas stays as it was.</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptMapLayoutTests
{
    private static WholeNode Node(string label, string kind) => new($"{kind}:{label}", label, kind, "area", [], "trusted", "deterministic", 1, Confirmed: false);

    private static WholeMapView Answer(IReadOnlyList<WholeNode> nodes, IReadOnlyList<WholeEdge>? edges = null) =>
        new(1, "v1", false, DateTimeOffset.UnixEpoch, null, "nodes", new WholeCounts(nodes.Count, edges?.Count ?? 0, new Dictionary<string, int>()), [], [], false, Nodes: nodes, Edges: edges ?? []);

    private static List<WholeNode> Forty() =>
    [
        .. Enumerable.Range(0, 10).Select(i => Node(string.Create(CultureInfo.InvariantCulture, $"Record{i:00}"), i % 2 == 0 ? "record" : "decision")),
        .. Enumerable.Range(0, 20).Select(i => Node(string.Create(CultureInfo.InvariantCulture, $"Feature{i:00}"), (i % 4) switch { 0 => "feature", 1 => "surface", 2 => "action", _ => "flow" })),
        .. Enumerable.Range(0, 10).Select(i => Node(string.Create(CultureInfo.InvariantCulture, $"File{i:00}.cs"), "code")),
    ];

    [Fact]
    public void A_concept_map_draws_why_product_and_code_as_three_bands()
    {
        var map = WholeMapLayout.PlaceConceptMap(Answer([Node("ADR", "decision"), Node("Login", "feature"), Node("Login.cs", "code")]), 1440);

        Assert.True(map.AreaBands!.Where(b => !b.Sub).Select(b => b.Title).SequenceEqual(["Why", "Product", "Code"], StringComparer.Ordinal));
        Assert.Empty(map.AreaBands!.Where(b => b.Sub));
    }

    [Fact]
    public void Records_and_decisions_sit_left_of_features_and_code_sits_right()
    {
        var map = WholeMapLayout.PlaceConceptMap(Answer([Node("R1", "record"), Node("D1", "decision"), Node("F1", "feature"), Node("S1", "surface"), Node("A1", "action"), Node("C1", "code")]), 1440);

        var x = map.Nodes.ToDictionary(n => n.Label, n => n.Rect.X, StringComparer.Ordinal);
        Assert.Equal(x["R1"], x["D1"]);
        Assert.Equal(x["F1"], x["S1"]);
        Assert.Equal(x["F1"], x["A1"]);
        Assert.True(x["D1"] < x["F1"]);
        Assert.True(x["F1"] < x["C1"]);
    }

    [Fact]
    public void Forty_nodes_fit_a_1280_stage_at_a_readable_scale_with_no_overlap()
    {
        var map = WholeMapLayout.PlaceConceptMap(Answer(Forty()), 1280, 1280, 600);

        Assert.Equal(40, map.Nodes.Count);
        var scale = Math.Min(1, Math.Min(1280 / map.World.Width, 600 / map.World.Height));
        Assert.True(scale >= WholeDrillIn.MinZoom, $"fit {scale.ToString("0.00", CultureInfo.InvariantCulture)}");
        for (var i = 0; i < map.Nodes.Count; i++)
        {
            for (var j = i + 1; j < map.Nodes.Count; j++)
            {
                Assert.False(map.Nodes[i].Rect.Intersects(map.Nodes[j].Rect), $"{map.Nodes[i].Label} overlaps {map.Nodes[j].Label}");
            }
        }
    }

    [Fact]
    public void An_empty_band_takes_no_column_and_is_noted()
    {
        var map = WholeMapLayout.PlaceConceptMap(Answer([Node("F1", "feature"), Node("C1", "code")]), 1440);

        var why = map.AreaBands!.Single(b => string.Equals(b.Title, "Why", StringComparison.Ordinal));
        Assert.True(why.IsEmpty);
        var product = map.AreaBands!.Single(b => string.Equals(b.Title, "Product", StringComparison.Ordinal));
        Assert.Equal(16, product.Rect.X);   // the empty Why band takes no column: Product starts at the margin
    }

    [Fact]
    public void Every_edge_between_placed_nodes_is_drawn_and_one_to_a_missing_node_is_left_out()
    {
        var nodes = new[] { Node("F1", "feature"), Node("C1", "code") };
        var edges = new WholeEdge[] { new("feature:F1", "code:C1", "calls", "l", "deterministic", 1, Confirmed: true), new("feature:F1", "code:Gone", "calls", "l", "deterministic", 1, Confirmed: true) };

        var map = WholeMapLayout.PlaceConceptMap(Answer(nodes, edges), 1440);

        Assert.Single(map.Edges);
    }

    [Fact]
    public void The_area_plan_is_the_default_and_its_bands_are_unchanged()
    {
        var nodes = new[] { Node("GetRoute", "route"), Node("Orders", "table"), Node("OrderService", "code") };

        var map = AreaCanvasLayout.Place(nodes, [], 1440);
        var same = AreaCanvasLayout.Place(nodes, [], 1440, new StageSize(0, 0), BandPlan.Area);

        Assert.True(map.AreaBands!.Where(b => !b.Sub).Select(b => b.Title).SequenceEqual(["Entry points", "Core", "Data and effects"], StringComparer.Ordinal));
        Assert.Equal(map.World, same.World);
        Assert.Equal(map.Nodes.Select(n => n.Rect), same.Nodes.Select(n => n.Rect));
    }
}
