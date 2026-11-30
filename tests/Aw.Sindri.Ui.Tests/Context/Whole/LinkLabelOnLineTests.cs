using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// #4581: a link label that slid off the middle of its stretch lies on the line the canvas draws for its link. The column map draws a link from centre to centre;
/// an opened area draws one between two columns from the nodes' sides, so there the two lines differ everywhere but at the middle.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinkLabelOnLineTests
{
    // A slid label's centre is on the drawn line by arithmetic; 1 px is room for rounding only, far under the 25 px the centres' line is off in the case below.
    private const double Tolerance = 1;

    private static WholeNode Node(string label, string kind) => new($"code:{label}", label, kind, "area", [], "trusted", "deterministic", 1, Confirmed: false);

    // An opened area: seven routes, four Core nodes in one column, one table. The link runs from the last route (row 7) up to the table (row 1), across Core.
    // Its line is drawn from (156, 350) to (392.8, 86); the middle of the run (x 254.4 to 294.4, y 208 to 228) lies on the fourth Core node (y 204 to 232).
    private static WholeMapGeometry RouteToTable()
    {
        List<WholeNode> nodes =
        [
            Node("RouteA", "route"), Node("RouteB", "route"), Node("RouteC", "route"), Node("RouteD", "route"), Node("RouteE", "route"), Node("RouteF", "route"), Node("RouteG", "route"),
            Node("SvcA", "code"), Node("SvcB", "code"), Node("SvcC", "code"), Node("SvcD", "code"),
            Node("TableA", "table"),
        ];
        List<WholeEdge> links = [new("code:RouteG", "code:TableA", "reads", "l", "deterministic", 1, Confirmed: true)];
        return AreaCanvasLayout.Place(nodes, links, 1440, 3000, 3000);
    }

    [Fact]
    public void A_label_that_slides_on_an_opened_area_lies_on_the_line_drawn_from_the_nodes_sides()
    {
        var geometry = RouteToTable();
        var edge = Assert.Single(geometry.Edges);
        var route = geometry.Nodes.Single(n => string.Equals(n.Label, "RouteG", StringComparison.Ordinal)).Rect;
        var table = geometry.Nodes.Single(n => string.Equals(n.Label, "TableA", StringComparison.Ordinal)).Rect;

        var pill = Assert.Single(WholePillLayout.Place(geometry, geometry.Edges, focus: null, scale: 1, _ => (40, 20)));

        // The setup: the line is drawn from the route's right side to the table's left side, and the label slid off the middle of the run.
        Assert.Equal((route.Right, route.CenterY, table.X, table.CenterY), (edge.X1, edge.Y1, edge.X2, edge.Y2));
        Assert.True(Math.Abs(pill.X - ((route.Right + table.X) / 2)) > 20, $"the label at ({Show(pill.X)}, {Show(pill.Y)}) did not slide off the middle of the run");
        var off = Distance(pill.X, pill.Y, edge);
        Assert.True(off <= Tolerance, $"the label's centre ({Show(pill.X)}, {Show(pill.Y)}) is {Show(off)} px off the line drawn from ({Show(edge.X1)}, {Show(edge.Y1)}) to ({Show(edge.X2)}, {Show(edge.Y2)})");
    }

    [Theory]
    [InlineData(0.64)]
    [InlineData(1.08)]
    public void Every_slid_label_lies_on_the_line_drawn_for_its_link(double scale)
    {
        var slid = 0;
        List<(string Name, WholeMapGeometry Geometry)> layouts = [.. LinkLabelObstaclesTests.Layouts(), ("an opened area, a route to a table across Core", RouteToTable())];
        foreach (var (name, geometry) in layouts)
        {
            var rects = geometry.Nodes.GroupBy(n => n.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Rect, StringComparer.Ordinal);

            // One link at a time: its label is then the only one, so no other label moves it off its place. Every link, so every hover state's links too.
            foreach (var edge in geometry.Edges)
            {
                var pills = WholePillLayout.Place(geometry, [edge], edge.From, scale, words => WholePillPlacer.SizeOf(words, scale));
                if (pills.Count == 0 || OnTheMiddle(pills[0], rects[edge.From], rects[edge.To]))
                {
                    continue;   // left out, or on the middle of its stretch (the place it had before #4581)
                }

                var off = Distance(pills[0].X, pills[0].Y, edge);
                Assert.True(off <= Tolerance, $"{name}, zoom {Show(scale)}: the slid label of {edge.From} -> {edge.To} at ({Show(pills[0].X)}, {Show(pills[0].Y)}) is {Show(off)} px off its line from ({Show(edge.X1)}, {Show(edge.Y1)}) to ({Show(edge.X2)}, {Show(edge.Y2)})");
                slid++;
            }
        }

        Assert.True(slid > 0, "no layout slid a label, so the check above checked nothing");
    }

    // Whether the label is centred on the run between the two nodes (its x is the run's middle) or on the rise between them (its y is the rise's middle).
    private static bool OnTheMiddle(WholePill pill, WholeRect a, WholeRect b)
    {
        var (left, right) = a.X <= b.X ? (a, b) : (b, a);
        var (top, bottom) = a.Y <= b.Y ? (a, b) : (b, a);
        return Math.Abs(pill.X - ((left.Right + right.X) / 2)) < 0.01 || Math.Abs(pill.Y - ((top.Bottom + bottom.Y) / 2)) < 0.01;
    }

    // How far a point is from the drawn segment.
    private static double Distance(double x, double y, PlacedEdge edge)
    {
        var (dx, dy) = (edge.X2 - edge.X1, edge.Y2 - edge.Y1);
        var length = (dx * dx) + (dy * dy);
        var along = length > 0 ? Math.Clamp((((x - edge.X1) * dx) + ((y - edge.Y1) * dy)) / length, 0, 1) : 0;
        var (px, py) = (edge.X1 + (along * dx) - x, edge.Y1 + (along * dy) - y);
        return Math.Sqrt((px * px) + (py * py));
    }

    private static string Show(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
