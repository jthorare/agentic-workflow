using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// #4677: a link label that slid off a heading sits in the middle of the free part of its gap, with the same air to the node on one side as to the heading on the
/// other, and a link whose drawn line runs behind a third node gets no slid label (it is left out, as before #4678). A label whose centred place is free keeps it.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinkLabelSlidCentreTests
{
    private const double LabelWidth = 40;
    private const double LabelHeight = 20;

    // A label in the middle of its free part has the same air on both sides by arithmetic; 1 px is room for rounding only, far under the 36 px and more the cases below are off.
    private const double Tolerance = 1;

    private static WholeNode Node(string label, string kind) => new($"code:{label}", label, kind, "area", [], "trusted", "deterministic", 1, Confirmed: false);

    private static PlacedNode Placed(string label, string kind, WholeRect rect) => new($"code:{label}", label, kind, 0, rect, Confirmed: true);

    private static PlacedEdge Link(string from, string to, (double X1, double Y1, double X2, double Y2) line) =>
        new($"code:{from}", $"code:{to}", "reads", Confirmed: true, line.X1, line.Y1, line.X2, line.Y2);

    // The column map, one column: a decision in the Intent band (100 to 128) reads a feature in the Product band, drawn from centre to centre at x 180.
    // The Product band's 24 px heading row lies on 200 to 224. With the feature in the band's second row (268) the gap is 128 to 268 and its middle
    // (188 to 208) lies on the heading: 72 px are free over the heading (128 to 200). With the feature in the first row (224) the middle (166 to 186) is free.
    private static WholeMapGeometry BandGap(double featureTop)
    {
        var decision = new WholeRect(100, 100, 160, 28);
        var feature = new WholeRect(100, featureTop, 160, 28);
        List<PlacedNode> nodes = [Placed("Decision", "decision", decision), Placed("Feature", "feature", feature)];
        List<PlacedBand> bands = [new(WholeBand.Intent, 100, 28), new(WholeBand.Product, 224, 72)];
        var link = Link("Decision", "Feature", (decision.CenterX, decision.CenterY, feature.CenterX, feature.CenterY));
        return new WholeMapGeometry(new WholeRect(0, 0, 400, 320), ByArea: false, [], [], nodes, [], [link], [], bands);
    }

    // An opened area whose Core stacks two sub-groups: PayRequest (72 to 100) reads PayService (260 to 288) under it, drawn from bottom edge to top edge at x 86.
    // The "Services and rules" heading lies on 180 to 200, on the middle of the gap (170 to 190): 80 px are free over it (100 to 180).
    private static WholeMapGeometry SubGroupGap()
    {
        var request = new WholeRect(16, 72, 140, 28);
        var service = new WholeRect(16, 260, 140, 28);
        List<PlacedNode> nodes = [Placed("PayRequest", "code", request), Placed("PayService", "code", service)];
        List<PlacedAreaBand> headings =
        [
            new("Core", "what the area does", 2, new WholeRect(16, 0, 274, 38), Sub: false),
            new("Requests", string.Empty, 1, new WholeRect(16, 48, 140, 20), Sub: true),
            new("Services and rules", string.Empty, 1, new WholeRect(16, 180, 274, 20), Sub: true),
        ];
        var link = Link("PayRequest", "PayService", (request.CenterX, request.Bottom, service.CenterX, service.Y));
        return new WholeMapGeometry(new WholeRect(0, 0, 306, 304), ByArea: false, [], [], nodes, [], [link], [], [], headings);
    }

    // An opened area, first row: RouteA (16 to 156), a Core node from 168 on, TableA (454 to 594). RouteA reads TableA, drawn from RouteA's right side to
    // TableA's left side at y 86, behind the Core node. The run is 156 to 454 and its middle (285 to 325) lies on a 140 px wide node (168 to 308), with 146 px free
    // on its right; a 60 px wide node (168 to 228) leaves the middle free.
    private static WholeMapGeometry RowWithThird(double thirdWidth)
    {
        var route = new WholeRect(16, 72, 140, 28);
        var table = new WholeRect(454, 72, 140, 28);
        List<PlacedNode> nodes =
        [
            Placed("RouteA", "route", route),
            Placed("PayRequest", "code", new WholeRect(168, 72, thirdWidth, 28)),
            Placed("RefundEligibilityApprovalService", "code", new WholeRect(168, 148, 274, 28)),
            Placed("TableA", "table", table),
        ];
        List<PlacedAreaBand> headings =
        [
            new("Entry points", "routes", 1, new WholeRect(16, 0, 140, 38), Sub: false),
            new("Core", "what the area does", 2, new WholeRect(168, 0, 274, 38), Sub: false),
            new("Requests", string.Empty, 1, new WholeRect(168, 48, 140, 20), Sub: true),
            new("Services and rules", string.Empty, 1, new WholeRect(168, 124, 274, 20), Sub: true),
            new("Data and effects", "tables", 1, new WholeRect(454, 0, 140, 38), Sub: false),
        ];
        var link = Link("RouteA", "TableA", (route.Right, route.CenterY, table.X, table.CenterY));
        return new WholeMapGeometry(new WholeRect(0, 0, 610, 208), ByArea: false, [], [], nodes, [], [link], [], [], headings);
    }

    [Fact]
    public void A_label_slid_off_a_band_heading_sits_in_the_middle_of_its_free_part() =>
        AssertInTheMiddleOfItsFreePart("a cross-band link, the lower band's heading row in its gap", BandGap(featureTop: 268));

    [Fact]
    public void A_label_slid_off_a_sub_group_heading_sits_in_the_middle_of_its_free_part() =>
        AssertInTheMiddleOfItsFreePart("an opened area, a sub-group heading in the gap", SubGroupGap());

    [Fact]
    public void A_link_whose_line_runs_behind_a_third_node_gets_no_slid_label()
    {
        var geometry = RowWithThird(thirdWidth: 140);

        AssertNoLabelBesideTheThirdNode(geometry);
    }

    [Fact]
    public void A_link_behind_a_third_node_of_a_placed_opened_area_gets_no_slid_label()
    {
        // The layout's own numbers: RouteA, PayRequest and TableA share the first row; the long service under PayRequest makes Core 274 wide, so over 100 px are
        // free between PayRequest and TableA.
        List<WholeNode> nodes = [Node("RouteA", "route"), Node("PayRequest", "code"), Node("RefundEligibilityApprovalService", "code"), Node("TableA", "table")];
        List<WholeEdge> links = [new("code:RouteA", "code:TableA", "reads", "l", "deterministic", 1, Confirmed: true)];
        var geometry = AreaCanvasLayout.Place(nodes, links, 1440, 3000, 3000);

        AssertNoLabelBesideTheThirdNode(geometry);
    }

    [Fact]
    public void A_label_whose_centred_place_is_free_stays_on_the_middle_of_its_gap()
    {
        // The feature in the band's first row: the gap is 128 to 224, the label's centred place is 166 to 186, and the heading row (200 to 224) is under it.
        var geometry = BandGap(featureTop: 224);

        var pill = Assert.Single(WholePillLayout.Place(geometry, geometry.Edges, focus: null, scale: 1, _ => (LabelWidth, LabelHeight)));

        Assert.Equal(180, pill.X, 3);
        Assert.Equal(176, pill.Y, 3);
    }

    [Fact]
    public void A_centred_label_stays_when_a_third_node_lies_off_the_middle_of_the_run()
    {
        // The third node ends at 228 and the label's centred place is 285 to 325: the place the label had before #4678, so it keeps it.
        var geometry = RowWithThird(thirdWidth: 60);

        var pill = Assert.Single(WholePillLayout.Place(geometry, geometry.Edges, focus: null, scale: 1, _ => (LabelWidth, LabelHeight)));

        Assert.Equal(305, pill.X, 3);
        Assert.Equal(86, pill.Y, 3);
    }

    [Fact]
    public void A_slid_label_touches_no_obstacle()
    {
        List<(string Name, WholeMapGeometry Geometry)> cases =
        [
            ("a cross-band link, the lower band's heading row in its gap", BandGap(featureTop: 268)),
            ("an opened area, a sub-group heading in the gap", SubGroupGap()),
        ];
        foreach (var (name, geometry) in cases)
        {
            var obstacles = WholePillLayout.Obstacles(geometry);
            var centred = Centred(geometry);

            var pill = Assert.Single(WholePillLayout.Place(geometry, geometry.Edges, focus: null, scale: 1, _ => (LabelWidth, LabelHeight)));

            var rect = Box(pill);
            Assert.True(Math.Abs(rect.Y - centred.Y) > 1, $"{name}: the label at {Show(rect)} did not slide off its centred place at {Show(centred)}");
            foreach (var obstacle in obstacles)
            {
                Assert.False(rect.Intersects(obstacle), $"{name}: the slid label at {Show(rect)} covers {Show(obstacle)}");
            }
        }
    }

    private static void AssertInTheMiddleOfItsFreePart(string name, WholeMapGeometry geometry)
    {
        var obstacles = WholePillLayout.Obstacles(geometry);
        var centred = Centred(geometry);

        var pill = Assert.Single(WholePillLayout.Place(geometry, geometry.Edges, focus: null, scale: 1, _ => (LabelWidth, LabelHeight)));

        // The setup: the centred place lies on a heading, so the label slid, and it lies on nothing where it is.
        var rect = Box(pill);
        Assert.Contains(obstacles, centred.Intersects);
        foreach (var obstacle in obstacles)
        {
            Assert.False(rect.Intersects(obstacle), $"{name}: the slid label at {Show(rect)} covers {Show(obstacle)}");
        }

        var (over, under) = Air(rect, obstacles);
        Assert.True(
            Math.Abs(over - under) <= Tolerance,
            $"{name}: the label at {Show(rect)} has {Show(under)} px under it and {Show(over)} px over it, but a slid label sits in the middle of its free part, with {Show((over + under) / 2)} px on each side");
    }

    private static void AssertNoLabelBesideTheThirdNode(WholeMapGeometry geometry)
    {
        var edge = Assert.Single(geometry.Edges);
        var route = geometry.Nodes.Single(n => string.Equals(n.Label, "RouteA", StringComparison.Ordinal)).Rect;
        var third = geometry.Nodes.Single(n => string.Equals(n.Label, "PayRequest", StringComparison.Ordinal)).Rect;
        var table = geometry.Nodes.Single(n => string.Equals(n.Label, "TableA", StringComparison.Ordinal)).Rect;

        var pills = WholePillLayout.Place(geometry, geometry.Edges, focus: null, scale: 1, _ => (LabelWidth, LabelHeight));

        // The setup: the line is drawn from RouteA's right side to TableA's left side, through PayRequest, which lies on the middle of the run, and a label
        // with its 8 px to each side fits between PayRequest and TableA.
        Assert.Equal((route.Right, route.CenterY, table.X, table.CenterY), (edge.X1, edge.Y1, edge.X2, edge.Y2));
        Assert.Equal(route.Y, third.Y, 3);
        Assert.Equal(route.Y, table.Y, 3);
        Assert.InRange((route.Right + table.X) / 2, third.X, third.Right);
        Assert.True(table.X - third.Right > LabelWidth + 16 + 40, $"only {Show(table.X - third.Right)} px are free between PayRequest at {Show(third)} and TableA at {Show(table)}");

        var drawn = pills.Count > 0 ? Box(pills[0]) : default;
        var words = pills.Count > 0 ? pills[0].Style.Pill : string.Empty;
        Assert.True(
            pills.Count == 0,
            $"the link from RouteA to TableA runs behind PayRequest at {Show(third)}, but its \"{words}\" label is drawn at {Show(drawn)}, {Show(drawn.X - third.Right)} px right of that node; a link behind a third node has no label");
    }

    // The label's box from its centre.
    private static WholeRect Box(WholePill pill) => new(pill.X - (LabelWidth / 2), pill.Y - (LabelHeight / 2), LabelWidth, LabelHeight);

    // The centred place of the label of a link between two nodes one above the other: half way down the gap between them.
    private static WholeRect Centred(WholeMapGeometry geometry)
    {
        var (top, bottom) = (geometry.Nodes[0].Rect, geometry.Nodes[1].Rect);
        return new WholeRect(((top.CenterX + bottom.CenterX) / 2) - (LabelWidth / 2), top.Bottom + ((bottom.Y - top.Bottom - LabelHeight) / 2), LabelWidth, LabelHeight);
    }

    // The air over and under a label: up to the nearest obstacle that ends over it, down to the nearest that starts under it, of the obstacles in its column.
    private static (double Over, double Under) Air(WholeRect label, IReadOnlyList<WholeRect> obstacles)
    {
        List<WholeRect> inColumn = [.. obstacles.Where(o => o.X < label.Right && label.X < o.Right)];
        var over = label.Y - inColumn.Where(o => o.Bottom <= label.Y + 1e-6).Max(o => o.Bottom);
        var under = inColumn.Where(o => o.Y >= label.Bottom - 1e-6).Min(o => o.Y) - label.Bottom;
        return (over, under);
    }

    private static string Show(WholeRect r) => string.Create(CultureInfo.InvariantCulture, $"({r.X:0.#}, {r.Y:0.#}, {r.Width:0.#} x {r.Height:0.#})");

    private static string Show(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
