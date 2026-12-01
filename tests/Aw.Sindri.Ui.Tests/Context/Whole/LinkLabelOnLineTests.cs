using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// #4581: a link label that slid off the middle of its stretch lies on the line the canvas draws for its link. The column map draws a link from centre to centre;
/// an opened area draws one between two columns from the nodes' sides, so there the two lines differ everywhere but at the middle. #4677: the label slides off a
/// heading only; a link whose line passes through a third node has no slid label, so the first case below is a real side-to-side layout, and #4677 also holds a label centred on the middle of its stretch to the drawn line.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinkLabelOnLineTests
{
    // A slid label's centre is on the drawn line by arithmetic; 1 px is room for rounding only, far under the 16 px the centres' line is off in the case below.
    private const double Tolerance = 1;

    [Fact]
    public void A_label_on_an_opened_area_lies_on_the_line_drawn_from_the_nodes_sides()
    {
        var geometry = LinkLabelFreePartsTests.SideToSide();
        var edge = Assert.Single(geometry.Edges);
        var route = geometry.Nodes.Single(n => string.Equals(n.Label, "RouteG", StringComparison.Ordinal)).Rect;
        var table = geometry.Nodes.Single(n => string.Equals(n.Label, "TablePaymentRefundEligibilityApprovalHistory", StringComparison.Ordinal)).Rect;

        var pill = Assert.Single(WholePillLayout.Place(geometry, geometry.Edges, focus: null, scale: 1, _ => (40, 20)));

        // The setup: the line is drawn from the route's right side to the table's left side, and the two nodes differ in width by 200 px.
        Assert.Equal((route.Right, route.CenterY, table.X, table.CenterY), (edge.X1, edge.Y1, edge.X2, edge.Y2));
        Assert.Equal(200, table.Width - route.Width, precision: 6);
        var off = Distance(pill.X, pill.Y, edge);
        Assert.True(off <= Tolerance, $"the label's centre ({Show(pill.X)}, {Show(pill.Y)}) is {Show(off)} px off the line drawn from ({Show(edge.X1)}, {Show(edge.Y1)}) to ({Show(edge.X2)}, {Show(edge.Y2)})");
    }

    [Theory]
    [InlineData(0.64)]
    [InlineData(1.08)]
    public void Every_label_on_the_middle_of_its_stretch_lies_on_the_line_drawn_for_its_link(double scale)
    {
        var centred = 0;
        foreach (var (name, geometry) in LinkLabelFreePartsTests.Layouts())
        {
            var rects = geometry.Nodes.GroupBy(n => n.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Rect, StringComparer.Ordinal);

            // One link at a time: its label is then the only one, so no other label moves it off its place.
            foreach (var edge in geometry.Edges)
            {
                var pills = WholePillLayout.Place(geometry, [edge], edge.From, scale, words => WholePillPlacer.SizeOf(words, scale));
                if (pills.Count == 0 || !OnTheMiddle(pills[0], rects[edge.From], rects[edge.To]))
                {
                    continue;   // left out, or slid (the other check)
                }

                var off = Distance(pills[0].X, pills[0].Y, edge);
                Assert.True(off <= Tolerance, $"{name}, zoom {Show(scale)}: the centred label of {edge.From} -> {edge.To} at ({Show(pills[0].X)}, {Show(pills[0].Y)}) is {Show(off)} px off its line from ({Show(edge.X1)}, {Show(edge.Y1)}) to ({Show(edge.X2)}, {Show(edge.Y2)})");
                centred++;
            }
        }

        Assert.True(centred > 0, "no layout centred a label, so the check above checked nothing");
    }

    [Theory]
    [InlineData(0.64)]
    [InlineData(1.08)]
    public void Every_slid_label_lies_on_the_line_drawn_for_its_link(double scale)
    {
        var slid = 0;
        List<(string Name, WholeMapGeometry Geometry)> layouts = LinkLabelFreePartsTests.Layouts();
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
