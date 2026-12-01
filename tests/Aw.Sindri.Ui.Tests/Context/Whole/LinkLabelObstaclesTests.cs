using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// #4581: on every layout the whole map draws (columns, columns beside tiles, an opened area with sub-groups), no link label covers a node or a heading strip,
/// <see cref="WholePillLayout.Obstacles"/> is the one list that holds every strip, and a label slides along its gap before it is left out. #4677: a slid label
/// sits in the middle of the free part it lands in, and a link whose line passes through a third node has no slid label.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinkLabelObstaclesTests
{
    private static WholeNode Node(string label, string kind) => new($"code:{label}", label, kind, "area", [], "trusted", "deterministic", 1, Confirmed: false);

    private static WholeEdge Link(string from, string to) => new($"code:{from}", $"code:{to}", "reads", "l", "deterministic", 1, Confirmed: true);

    // An opened area whose Core stacks two sub-groups, with links inside Core, across the bands and down a band.
    private static WholeMapGeometry AreaCanvas()
    {
        List<WholeNode> nodes =
        [
            Node("RouteA", "route"), Node("RouteB", "route"), Node("RouteC", "route"), Node("RouteD", "route"),
            Node("PayRequest", "code"), Node("PayService", "code"), Node("RefundService", "code"),
            Node("TableA", "table"), Node("TableB", "table"), Node("TableC", "table"), Node("TableD", "table"),
        ];
        List<WholeEdge> links = [Link("PayRequest", "PayService"), Link("RouteD", "TableD"), Link("RouteA", "PayRequest"), Link("PayService", "TableB"), Link("RouteA", "RouteC"), Link("PayRequest", "RefundService")];
        return AreaCanvasLayout.Place(nodes, links, 1440, 3000, 3000);
    }

    private static WholeMapGeometry Mixed()
    {
        var full = WholeMapLayoutTests.Draft("nodes-small");
        return WholeMapLayout.PlaceMixed(full with { Detail = "areas", Nodes = null, Edges = null }, [WholeMapLayoutTests.Draft("area-open")]);
    }

    internal static List<(string Name, WholeMapGeometry Geometry)> Layouts() =>
    [
        ("the column map (nodes-small)", WholeMapLayout.Place(WholeMapLayoutTests.Draft("nodes-small"))),
        ("the column map (concept-open)", WholeMapLayout.Place(WholeMapLayoutTests.Draft("concept-open"))),
        ("columns beside tiles (nodes-small with area-open)", Mixed()),
        ("an opened area (area-open)", WholeMapLayout.Place(WholeMapLayoutTests.Draft("area-open"))),
        ("an opened area with sub-groups", AreaCanvas()),
    ];

    [Theory]
    [InlineData(0.64)]
    [InlineData(1.08)]
    public void No_link_label_covers_a_node_or_a_heading_on_any_layout(double scale)
    {
        var labels = 0;
        foreach (var (name, geometry) in Layouts())
        {
            var obstacles = WholePillLayout.Obstacles(geometry);

            // No focus, then each node hovered: a hovered node shows the labels of all its links, the ones to other columns too.
            foreach (var focus in (string?[])[null, .. geometry.Nodes.Select(n => n.Key)])
            {
                var drawn = WholeEdgeSelection.Visible(geometry.Edges, geometry.Nodes, focus);
                foreach (var pill in WholePillLayout.Place(geometry, drawn, focus, scale, words => WholePillPlacer.SizeOf(words, scale)))
                {
                    var (width, height) = WholePillPlacer.SizeOf(pill.Style.Pill, scale);
                    var rect = new WholeRect(pill.X - (width / 2), pill.Y - (height / 2), width, height);
                    foreach (var obstacle in obstacles)
                    {
                        Assert.False(rect.Intersects(obstacle), $"{name}, zoom {Show(scale)}, focus {focus ?? "none"}: the \"{pill.Style.Pill}\" label at {Show(rect)} covers {Show(obstacle)}");
                    }

                    labels++;
                }
            }
        }

        Assert.True(labels > 0, "no layout drew a label, so the check above checked nothing");
    }

    [Fact]
    public void A_wide_link_label_at_low_zoom_never_covers_a_tile()
    {
        // At zoom 0.3 a label is about twice as wide in world units (WholePillPlacer.SizeOf): 600 x 20 here, wide enough to reach the first tile (#4677).
        var geometry = Mixed();
        var tiles = geometry.Tiles.Select(t => t.Rect).ToList();
        Assert.NotEmpty(tiles);
        var labels = 0;
        foreach (var focus in (string?[])[null, .. geometry.Nodes.Select(n => n.Key)])
        {
            var drawn = WholeEdgeSelection.Visible(geometry.Edges, geometry.Nodes, focus);
            foreach (var pill in WholePillLayout.Place(geometry, drawn, focus, 0.3, _ => (600, 20)))
            {
                var rect = new WholeRect(pill.X - 300, pill.Y - 10, 600, 20);
                foreach (var tile in tiles)
                {
                    Assert.False(rect.Intersects(tile), $"focus {focus ?? "none"}: the \"{pill.Style.Pill}\" label at {Show(rect)} covers the tile at {Show(tile)}");
                }

                labels++;
            }
        }

        Assert.True(labels > 0, "no label was drawn, so the check above checked nothing");
    }

    [Fact]
    public void The_obstacles_hold_every_node_and_every_heading_strip_the_canvas_draws()
    {
        var layouts = Layouts();
        foreach (var (name, geometry) in layouts)
        {
            var obstacles = WholePillLayout.Obstacles(geometry);
            List<(string What, WholeRect Rect)> strips =
            [
                .. geometry.Nodes.Select(n => ($"node {n.Label}", n.Rect)),
                .. geometry.Bands.Select(b => ($"band heading {NodeBands.Title(b.Band)}", new WholeRect(0, b.LaneTop, geometry.World.Width, WholeMapLayout.LaneLabel))),
                .. geometry.Columns.Select(c => ($"column header {c.Label}", new WholeRect(c.Rect.X, c.Rect.Y, c.Rect.Width, WholeMapLayout.HeaderHeight))),
                .. (geometry.AreaBands ?? []).Select(b => ($"{(b.Sub ? "sub-group" : "area")} heading {b.Title}", b.Rect)),
                .. geometry.Tiles.Select(t => ($"tile {t.Key}", t.Rect)),
            ];
            foreach (var (what, rect) in strips)
            {
                var held = obstacles.Any(o => o == rect);
                Assert.True(held, $"{name}: the {what} at {Show(rect)} is not an obstacle for link labels");
            }
        }

        // Not vacuous: the layouts hold each kind of strip.
        Assert.Contains(layouts, l => l.Geometry.Bands.Count > 0 && l.Geometry.Columns.Count > 0);
        Assert.Contains(layouts, l => l.Geometry.Tiles.Count > 0);
        Assert.Contains(layouts, l => (l.Geometry.AreaBands ?? []).Any(b => b.Sub) && (l.Geometry.AreaBands ?? []).Any(b => !b.Sub));
    }

    [Fact]
    public void A_label_stays_on_the_middle_of_its_gap_when_the_middle_is_free()
    {
        var (from, to) = (new WholeRect(100, 100, 160, 28), new WholeRect(100, 260, 160, 28));
        var far = new WholeRect(0, 300, 400, 24);

        var placed = LinkLabelPlacer.Place(from, to, 42, 20, [from, to, far]);

        Assert.Equal(new WholeRect(159, 184, 42, 20), placed);
    }

    [Fact]
    public void A_label_slides_up_when_the_part_above_the_obstacle_is_free()
    {
        // The gap is 128 to 260 and the obstacle lies on 190 to 250: the middle (184 to 204) is taken, 128 to 190 is free.
        var (from, to) = (new WholeRect(100, 100, 160, 28), new WholeRect(100, 260, 160, 28));
        var strip = new WholeRect(0, 190, 400, 60);

        var placed = LinkLabelPlacer.Place(from, to, 42, 20, [from, to, strip]);

        Assert.Equal(new WholeRect(159, 149, 42, 20), placed);   // the middle of the free part (#4677): 21 px under the node, 21 px above the strip
    }

    [Fact]
    public void A_label_slides_down_when_only_the_part_below_the_obstacle_is_free()
    {
        // The obstacle lies on 128 to 188, from the upper node down: only 188 to 260 is free.
        var (from, to) = (new WholeRect(100, 100, 160, 28), new WholeRect(100, 260, 160, 28));
        var strip = new WholeRect(0, 128, 400, 60);

        var placed = LinkLabelPlacer.Place(from, to, 42, 20, [from, to, strip]);

        Assert.Equal(new WholeRect(159, 214, 42, 20), placed);   // the middle of the free part (#4677): 26 px under the strip, 26 px above the node
    }

    [Fact]
    public void A_label_is_left_out_when_no_place_on_the_gap_is_free()
    {
        var (from, to) = (new WholeRect(100, 100, 160, 28), new WholeRect(100, 260, 160, 28));
        var strip = new WholeRect(0, 140, 400, 104);   // 12 px free above (128 to 140), 16 px below (244 to 260): a 20 px label fits in neither

        Assert.Null(LinkLabelPlacer.Place(from, to, 42, 20, [from, to, strip]));
    }

    [Fact]
    public void A_slid_label_keeps_eight_px_to_each_of_its_two_nodes()
    {
        // 30 px are free above the strip (128 to 158): the label takes 136 to 156, 8 px under the node, and never the 128 to 148 right under it.
        var (from, to) = (new WholeRect(100, 100, 160, 28), new WholeRect(100, 260, 160, 28));
        var strip = new WholeRect(0, 158, 400, 102);

        var placed = LinkLabelPlacer.Place(from, to, 42, 20, [from, to, strip]);

        Assert.Equal(new WholeRect(159, 136, 42, 20), placed);
    }

    [Fact]
    public void A_slid_label_stays_on_the_line_between_the_two_nodes()
    {
        // The link runs from (50, 14) down and right to (110, 214). The strip on 100 to 124 takes the middle; the label slides to 152, the middle of the free
        // part under the strip (#4677; that middle is 48 px off the gap's, the one above the strip 50 px), where the line is at x 94.4.
        var (from, to) = (new WholeRect(0, 0, 100, 28), new WholeRect(60, 200, 100, 28));
        var strip = new WholeRect(0, 100, 400, 24);

        var placed = LinkLabelPlacer.Place(from, to, 40, 20, [from, to, strip]);

        _ = Assert.NotNull(placed);
        Assert.Equal(152, placed.Value.Y, 3);
        Assert.Equal(94.4, placed.Value.CenterX, 3);
    }

    [Fact]
    public void A_label_between_two_nodes_side_by_side_slides_past_a_heading_on_its_way()
    {
        // The run is 100 to 400 and a heading lies on 200 to 300: the middle (220 to 280) is taken, both sides are free.
        var (left, right) = (new WholeRect(0, 100, 100, 28), new WholeRect(400, 100, 100, 28));
        var between = new WholeRect(200, 90, 100, 50);

        var placed = LinkLabelPlacer.Place(left, right, 60, 14, [left, right, between]);

        _ = Assert.NotNull(placed);
        var rect = placed.Value;
        Assert.False(rect.Intersects(between), $"the label at {Show(rect)} covers the heading at {Show(between)}");
        Assert.True(rect.X >= left.Right + 8 && rect.Right <= right.X - 8, $"the label at {Show(rect)} is not 8 px off its nodes");
        Assert.Equal(114, rect.CenterY, 3);
        Assert.Equal(120, rect.X, 3);   // the middle of the free part (#4677): 20 px right of the node, 20 px left of the heading
    }

    [Fact]
    public void A_label_between_two_nodes_side_by_side_is_left_out_when_a_third_node_lies_on_its_line()
    {
        // The same run, but what lies on 200 to 300 is a node the line passes through: a label beside it would read as that node's (#4677).
        var (left, right) = (new WholeRect(0, 100, 100, 28), new WholeRect(400, 100, 100, 28));
        var between = new WholeRect(200, 90, 100, 50);
        List<WholeRect> nodes = [left, right, between];

        var placed = LinkLabelPlacer.Place(left, right, (60, 14), (nodes, nodes), (left.Right, left.CenterY, right.X, right.CenterY));

        Assert.False(placed.HasValue, $"a label is drawn at {Show(placed.GetValueOrDefault())}, beside the node at {Show(between)} that the link runs behind");
    }

    private static string Show(WholeRect r) => string.Create(CultureInfo.InvariantCulture, $"({r.X:0.#}, {r.Y:0.#}, {r.Width:0.#} x {r.Height:0.#})");

    private static string Show(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
