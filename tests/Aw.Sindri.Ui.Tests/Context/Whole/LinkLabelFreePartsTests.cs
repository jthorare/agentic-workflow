using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// #4677, on every layout the whole map draws: a link label that is not on the middle of its stretch sits in the middle of the free part it lands in, with the
/// same air on both sides, and no link whose drawn line passes through a third node has such a label. The free part is measured here by walking the label
/// along its line in quarter px steps, not by the placer's own arithmetic.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinkLabelFreePartsTests
{
    // A label in the middle of its free part has the same air on both sides by arithmetic; 1 px is room for rounding and for the quarter px steps of the walk.
    private const double Tolerance = 1;
    private const double Step = 0.25;

    // The air a label keeps to a node or a heading, less a hair: a label exactly 8 px off an obstacle is free.
    private const double Air = 8 - 1e-6;

    private static WholeNode Node(string label, string kind) => new($"code:{label}", label, kind, "area", [], "trusted", "deterministic", 1, Confirmed: false);

    private static PlacedNode Placed(string label, string kind, WholeRect rect) => new($"code:{label}", label, kind, 0, rect, Confirmed: true);

    private static WholeMapGeometry Area(IReadOnlyList<WholeNode> nodes, string from, string to) =>
        AreaCanvasLayout.Place(nodes, [new WholeEdge($"code:{from}", $"code:{to}", "reads", "l", "deterministic", 1, Confirmed: true)], 1440, 3000, 3000);

    // An opened area drawn side to side (#4677): the seventh route (140 px wide) reads a table in the first row of a 340 px wide column, across Core, so the line
    // rises from the route's right side to the table's left side and is not the line between the two centres, which is off it by (140 - 340) / 4 = 50 px at the middle.
    internal static WholeMapGeometry SideToSide() => Area(
        [
            Node("RouteA", "route"), Node("RouteB", "route"), Node("RouteC", "route"), Node("RouteD", "route"), Node("RouteE", "route"), Node("RouteF", "route"), Node("RouteG", "route"),
            Node("SvcA", "code"), Node("SvcB", "code"), Node("SvcC", "code"), Node("SvcD", "code"),
            Node("TablePaymentRefundEligibilityApprovalHistory", "table"),
        ],
        "RouteG",
        "TablePaymentRefundEligibilityApprovalHistory");

    // The column map, one column: a decision in the Intent band (100 to 128) reads a feature in the Product band's second row (268 to 296), drawn from centre
    // to centre. The Product band's heading row (200 to 224) lies on the middle of the gap, so the label slides.
    private static WholeMapGeometry BandGap()
    {
        var decision = new WholeRect(100, 100, 160, 28);
        var feature = new WholeRect(100, 268, 160, 28);
        List<PlacedNode> nodes = [Placed("Decision", "decision", decision), Placed("Feature", "feature", feature)];
        List<PlacedBand> bands = [new(WholeBand.Intent, 100, 28), new(WholeBand.Product, 224, 72)];
        PlacedEdge link = new("code:Decision", "code:Feature", "reads", Confirmed: true, decision.CenterX, decision.CenterY, feature.CenterX, feature.CenterY);
        return new WholeMapGeometry(new WholeRect(0, 0, 400, 320), ByArea: false, [], [], nodes, [], [link], [], bands);
    }

    // An opened area whose Core stacks two sub-groups: PayRequest (72 to 100) reads PayService (260 to 288) under it, drawn from bottom edge to top edge.
    // The "Services and rules" heading (180 to 200) lies on the middle of the gap, so the label slides.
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
        PlacedEdge link = new("code:PayRequest", "code:PayService", "reads", Confirmed: true, request.CenterX, request.Bottom, service.CenterX, service.Y);
        return new WholeMapGeometry(new WholeRect(0, 0, 306, 304), ByArea: false, [], [], nodes, [], [link], [], [], headings);
    }

    // Every layout LinkLabelObstaclesTests checks, two gaps with a heading on their middle (a label slides there), a link that slides sideways off a heading, and
    // two opened areas whose link runs behind a third node: across Core from the seventh route to the table, and along the first row behind PayRequest.
    internal static List<(string Name, WholeMapGeometry Geometry)> Layouts() =>
    [
        .. LinkLabelObstaclesTests.Layouts(),
        ("a cross-band link, the lower band's heading row in its gap", BandGap()),
        ("an opened area, a sub-group heading in the gap", SubGroupGap()),
        ("an opened area, a route to a wide table side to side", SideToSide()),
        ("an opened area, a route to a table behind a Core node", Area(
            [
                Node("RouteA", "route"), Node("RouteB", "route"), Node("RouteC", "route"), Node("RouteD", "route"), Node("RouteE", "route"), Node("RouteF", "route"), Node("RouteG", "route"),
                Node("SvcA", "code"), Node("SvcB", "code"), Node("SvcC", "code"), Node("SvcD", "code"),
                Node("TableA", "table"),
            ],
            "RouteG",
            "TableA")),
        ("an opened area, a first-row link behind PayRequest", Area(
            [Node("RouteA", "route"), Node("PayRequest", "code"), Node("RefundEligibilityApprovalService", "code"), Node("TableA", "table")],
            "RouteA",
            "TableA")),
    ];

    [Theory]
    [InlineData(0.64)]
    [InlineData(1.08)]
    public void Every_slid_label_sits_in_the_middle_of_its_free_part_on_every_layout(double scale)
    {
        var slid = 0;
        foreach (var (name, geometry) in Layouts())
        {
            var obstacles = WholePillLayout.Obstacles(geometry);
            var rects = Rects(geometry);

            // One link at a time: its label is then the only one, so no other label moves it off its place. Every link, so every hover state's links too.
            foreach (var edge in geometry.Edges)
            {
                var (from, to) = (rects[edge.From], rects[edge.To]);
                if (Label(geometry, edge, scale) is not { } label || OnTheMiddle(label, from, to))
                {
                    continue;   // left out, or on the middle of its stretch (the place it had before #4581)
                }

                var line = (edge.X1, edge.Y1, edge.X2, edge.Y2);
                var upright = OffTheMiddleOfItsFreePart(label, (from, to), obstacles, line);
                var sideways = OffTheMiddleOfItsFreePart(Turned(label), (Turned(from), Turned(to)), [.. obstacles.Select(Turned)], (line.Y1, line.X1, line.Y2, line.X2));
                Assert.True(
                    upright is null || sideways is null,
                    $"{name}, zoom {Show(scale)}: the slid label of {edge.From} -> {edge.To} at {Show(label)} is not in the middle of its free part. Between nodes one above the other: {upright}. Between nodes side by side: {sideways}.");
                slid++;
            }
        }

        Assert.True(slid > 0, "no layout slid a label, so the check above checked nothing");
    }

    [Theory]
    [InlineData(0.64)]
    [InlineData(1.08)]
    public void No_link_whose_line_passes_through_a_third_node_has_a_slid_label_on_any_layout(double scale)
    {
        var behind = 0;
        foreach (var (name, geometry) in Layouts())
        {
            var rects = Rects(geometry);
            foreach (var edge in geometry.Edges)
            {
                var third = geometry.Nodes.FirstOrDefault(n => !IsAnEnd(edge, n) && PassesThrough(edge, n.Rect));
                if (third is null)
                {
                    continue;
                }

                behind++;
                if (Label(geometry, edge, scale) is { } label)
                {
                    Assert.True(
                        OnTheMiddle(label, rects[edge.From], rects[edge.To]),
                        $"{name}, zoom {Show(scale)}: the link {edge.From} -> {edge.To} runs behind {third.Label} at {Show(third.Rect)}, but its label slid to {Show(label)}; a link behind a third node has its label on the middle of its stretch or none");
                }
            }
        }

        Assert.True(behind > 0, "no layout has a link behind a third node, so the check above checked nothing");
    }

    // A dense area: 8 routes, 24 services and rules, 8 tables, and 30 links across it (each service reads a route or a table, so the lines cross Core).
    private static WholeMapGeometry Dense()
    {
        List<WholeNode> nodes =
        [
            .. Enumerable.Range(0, 8).Select(i => Node(string.Create(CultureInfo.InvariantCulture, $"Route{i:00}"), "route")),
            .. Enumerable.Range(0, 24).Select(i => Node(string.Create(CultureInfo.InvariantCulture, $"Svc{i:00}"), "code")),
            .. Enumerable.Range(0, 8).Select(i => Node(string.Create(CultureInfo.InvariantCulture, $"Table{i:00}"), "table")),
        ];
        var edges = Enumerable.Range(0, 30)
            .Select(i => i < 15
                ? new WholeEdge(string.Create(CultureInfo.InvariantCulture, $"code:Route{i % 8:00}"), string.Create(CultureInfo.InvariantCulture, $"code:Svc{i * 5 % 24:00}"), "reads", "l", "deterministic", 1, Confirmed: true)
                : new WholeEdge(string.Create(CultureInfo.InvariantCulture, $"code:Svc{i * 7 % 24:00}"), string.Create(CultureInfo.InvariantCulture, $"code:Table{i % 8:00}"), "reads", "l", "deterministic", 1, Confirmed: true))
            .ToList();
        return AreaCanvasLayout.Place(nodes, edges, 1440, 3000, 3000);
    }

    // How many of the dense area's links have a label when all are drawn, at each zoom; a change that drops most labels turns this red. The first run sets the numbers.
    [Theory]
    [InlineData(1.08, -1)]   // lead: set from the first run
    [InlineData(0.64, -1)]   // lead: set from the first run
    public void The_dense_area_labels_this_many_links(double scale, int expected)
    {
        var geometry = Dense();

        var labelled = WholePillLayout.Place(geometry, geometry.Edges, focus: null, scale, words => WholePillPlacer.SizeOf(words, scale)).Count;

        Assert.Equal(expected, labelled);
    }

    private static bool IsAnEnd(PlacedEdge edge, PlacedNode node) => string.Equals(node.Key, edge.From, StringComparison.Ordinal) || string.Equals(node.Key, edge.To, StringComparison.Ordinal);

    private static Dictionary<string, WholeRect> Rects(WholeMapGeometry geometry) =>
        geometry.Nodes.GroupBy(n => n.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Rect, StringComparer.Ordinal);

    // The box of the link's label when the link is the only one drawn, or null when it has none.
    private static WholeRect? Label(WholeMapGeometry geometry, PlacedEdge edge, double scale)
    {
        var pills = WholePillLayout.Place(geometry, [edge], edge.From, scale, words => WholePillPlacer.SizeOf(words, scale));
        if (pills.Count == 0)
        {
            return null;
        }

        var (width, height) = WholePillPlacer.SizeOf(pills[0].Style.Pill, scale);
        return new WholeRect(pills[0].X - (width / 2), pills[0].Y - (height / 2), width, height);
    }

    // Whether the label is on the middle of the run between the two nodes (side by side) or of the rise between them (one above the other).
    private static bool OnTheMiddle(WholeRect label, WholeRect a, WholeRect b) => OnTheMiddleOfTheRise(label, a, b) || OnTheMiddleOfTheRise(Turned(label), Turned(a), Turned(b));

    private static bool OnTheMiddleOfTheRise(WholeRect label, WholeRect a, WholeRect b)
    {
        var (top, bottom) = a.Y <= b.Y ? (a, b) : (b, a);
        return Math.Abs(label.CenterY - ((top.Bottom + bottom.Y) / 2)) < 0.01;   // its x is on the drawn line, which is not the middle of the centres (#4677)
    }

    // Null when the label, between two nodes one above the other, follows the rule; else what is wrong. The rule: the label lies in the gap, 8 px off each
    // node, with its centre on the line, in the middle of the stretch of heights at which it keeps 8 px to everything over and under it. A label that has
    // no such height where it is (a node's own 8 px leave it less to an obstacle) sits 8 px off one of its two nodes.
    private static string? OffTheMiddleOfItsFreePart(WholeRect label, (WholeRect A, WholeRect B) ends, IReadOnlyList<WholeRect> obstacles, (double X1, double Y1, double X2, double Y2) drawn)
    {
        var (top, bottom) = ends.A.Y <= ends.B.Y ? ends : (ends.B, ends.A);
        var (low, high) = (top.Bottom + 8, bottom.Y - 8 - label.Height);
        if (label.Y < low - 1e-6 || label.Y > high + 1e-6)
        {
            return $"its top {Show(label.Y)} is not in the gap's {Show(low)} to {Show(high)}";
        }

        var line = LineOf(drawn, ends);
        if (Math.Abs(CentreAt(line, label.CenterY) - label.CenterX) > Tolerance)
        {
            return $"its centre {Show(label.CenterX)} is off the line, which is at {Show(CentreAt(line, label.CenterY))} there";
        }

        if (!Free(label, label.Y, obstacles, line))
        {
            return OffBothEnds(label.Y, low, high);
        }

        var (first, last) = FreeAround(label, (low, high), obstacles, line);
        var middle = (first + last) / 2;
        return Math.Abs(label.Y - middle) <= Tolerance ? null : $"its top is at {Show(label.Y)}, but its free part runs from {Show(first)} to {Show(last)}, with the middle at {Show(middle)}";
    }

    // The line a slid label follows: the drawn one, or the one between the centres when the drawn one does not rise.
    private static (double X1, double Y1, double X2, double Y2) LineOf((double X1, double Y1, double X2, double Y2) drawn, (WholeRect A, WholeRect B) ends) =>
        Math.Abs(drawn.Y2 - drawn.Y1) > 1e-9 ? drawn : (ends.A.CenterX, ends.A.CenterY, ends.B.CenterX, ends.B.CenterY);

    // A label with less than 8 px to an obstacle follows the rule only 8 px off one of its two nodes: at an end of the gap.
    private static string? OffBothEnds(double top, double low, double high) =>
        Math.Abs(top - low) < 1e-6 || Math.Abs(top - high) < 1e-6 ? null : $"it has less than 8 px to an obstacle at {Show(top)}, and is not 8 px off a node ({Show(low)} or {Show(high)})";

    // The stretch of tops around the label's own at which the label, moved along the line, keeps 8 px to everything over and under it.
    private static (double First, double Last) FreeAround(WholeRect label, (double Low, double High) gap, IReadOnlyList<WholeRect> obstacles, (double X1, double Y1, double X2, double Y2) line)
    {
        var (first, last) = (label.Y, label.Y);
        while (first - Step >= gap.Low && Free(label, first - Step, obstacles, line))
        {
            first -= Step;
        }

        while (last + Step <= gap.High && Free(label, last + Step, obstacles, line))
        {
            last += Step;
        }

        // The walk stops a step short of an end of the gap it cannot land on exactly.
        return (first - gap.Low < Step ? gap.Low : first, gap.High - last < Step ? gap.High : last);
    }

    // Whether the label with its top at a height, its centre on the line, keeps 8 px to every obstacle over and under it.
    private static bool Free(WholeRect label, double top, IReadOnlyList<WholeRect> obstacles, (double X1, double Y1, double X2, double Y2) line)
    {
        var withAir = new WholeRect(CentreAt(line, top + (label.Height / 2)) - (label.Width / 2), top - Air, label.Width, label.Height + (2 * Air));
        return !obstacles.Any(withAir.Intersects);
    }

    // Where the line is at a height.
    private static double CentreAt((double X1, double Y1, double X2, double Y2) line, double y) => line.X1 + ((line.X2 - line.X1) * (y - line.Y1) / (line.Y2 - line.Y1));

    // Whether the drawn line has a point inside the rectangle, from 2000 points along it.
    private static bool PassesThrough(PlacedEdge edge, WholeRect rect) =>
        Enumerable.Range(0, 2001).Select(i => i / 2000d).Any(t => Inside(rect, edge.X1 + ((edge.X2 - edge.X1) * t), edge.Y1 + ((edge.Y2 - edge.Y1) * t)));

    private static bool Inside(WholeRect rect, double x, double y) => x > rect.X && x < rect.Right && y > rect.Y && y < rect.Bottom;

    private static WholeRect Turned(WholeRect rect) => new(rect.Y, rect.X, rect.Height, rect.Width);

    private static string Show(WholeRect r) => string.Create(CultureInfo.InvariantCulture, $"({r.X:0.#}, {r.Y:0.#}, {r.Width:0.#} x {r.Height:0.#})");

    private static string Show(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
