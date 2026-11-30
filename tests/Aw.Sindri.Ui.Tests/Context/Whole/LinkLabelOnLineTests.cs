using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// #4581: a link label that slid off the middle of its stretch lies on the line the canvas draws for its link. The column map draws a link from centre to centre;
/// an opened area draws one between two columns from the nodes' sides, so there the two lines differ everywhere but at the middle. #4677: the label slides off a
/// heading only; a link whose line passes through a third node has no slid label, so the case below runs across a sub-group heading and behind no node.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinkLabelOnLineTests
{
    // A slid label's centre is on the drawn line by arithmetic; 1 px is room for rounding only, far under the 16 px the centres' line is off in the case below.
    private const double Tolerance = 1;

    private static PlacedNode Placed(string label, string kind, WholeRect rect) => new($"code:{label}", label, kind, 0, rect, Confirmed: true);

    // An opened area: a route in the seventh row (336 to 364), Core with a "Services and rules" heading on 212 to 232, a table in the first row (72 to 100).
    // The link runs from the route up to the table, across Core: its line is drawn from (156, 350) to (454, 86). The middle of the run (x 285 to 325,
    // y 208 to 228) lies on the heading, and the line passes through no node: SvcA ends at x 308 and the line is right of x 438 at its height.
    internal static WholeMapGeometry RouteToTable()
    {
        var route = new WholeRect(16, 336, 140, 28);
        var table = new WholeRect(454, 72, 140, 28);
        List<PlacedNode> nodes = [Placed("RouteG", "route", route), Placed("SvcA", "code", new WholeRect(168, 72, 140, 28)), Placed("TableA", "table", table)];
        List<PlacedAreaBand> headings =
        [
            new("Entry points", "routes", 1, new WholeRect(16, 0, 140, 38), Sub: false),
            new("Core", "what the area does", 1, new WholeRect(168, 0, 274, 38), Sub: false),
            new("Requests", string.Empty, 1, new WholeRect(168, 48, 140, 20), Sub: true),
            new("Services and rules", string.Empty, 0, new WholeRect(168, 212, 274, 20), Sub: true),
            new("Data and effects", "tables", 1, new WholeRect(454, 0, 140, 38), Sub: false),
        ];
        PlacedEdge link = new("code:RouteG", "code:TableA", "reads", Confirmed: true, route.Right, route.CenterY, table.X, table.CenterY);
        return new WholeMapGeometry(new WholeRect(0, 0, 610, 380), ByArea: false, [], [], nodes, [], [link], [], [], headings);
    }

    [Fact]
    public void A_label_that_slides_on_an_opened_area_lies_on_the_line_drawn_from_the_nodes_sides()
    {
        var geometry = RouteToTable();
        var edge = Assert.Single(geometry.Edges);
        var route = geometry.Nodes.Single(n => string.Equals(n.Label, "RouteG", StringComparison.Ordinal)).Rect;
        var table = geometry.Nodes.Single(n => string.Equals(n.Label, "TableA", StringComparison.Ordinal)).Rect;

        var pill = Assert.Single(WholePillLayout.Place(geometry, geometry.Edges, focus: null, scale: 1, _ => (40, 20)));

        // The setup: the line is drawn from the route's right side to the table's left side, and the label slid off the middle of the run, which a heading takes.
        Assert.Equal((route.Right, route.CenterY, table.X, table.CenterY), (edge.X1, edge.Y1, edge.X2, edge.Y2));
        Assert.Contains(geometry.AreaBands ?? [], b => b.Rect.Contains((route.Right + table.X) / 2, (route.CenterY + table.CenterY) / 2));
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
