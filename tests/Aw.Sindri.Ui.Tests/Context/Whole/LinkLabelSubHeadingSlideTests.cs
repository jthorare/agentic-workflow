using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// #4581: a link label never covers a heading of an opened area's canvas, a sub-group's ("Services and rules") as little as a band's ("Core"),
/// and a label whose centre place lies on a band's heading row slides to the free part of the gap before it is left out.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinkLabelSubHeadingSlideTests
{
    private static WholeNode Node(string label, string kind) => new($"code:{label}", label, kind, "area", [], "trusted", "deterministic", 1, Confirmed: false);

    private static WholeEdge Link(string from, string to) => new($"code:{from}", $"code:{to}", "reads", "l", "deterministic", 1, Confirmed: true);

    [Theory]
    [InlineData(0.64)]
    [InlineData(1.08)]
    public void A_link_label_never_covers_a_heading_of_an_opened_area_sub_group_headings_too(double scale)
    {
        // Core stacks Requests over Services and rules, so the "Services and rules" heading lies in the gap between PayRequest and PayService.
        // The fourth route and the fourth table sit below every Core node: the label of their link has free room, so a label is always drawn.
        List<WholeNode> nodes =
        [
            Node("RouteA", "route"), Node("RouteB", "route"), Node("RouteC", "route"), Node("RouteD", "route"),
            Node("PayRequest", "code"), Node("PayService", "code"),
            Node("TableA", "table"), Node("TableB", "table"), Node("TableC", "table"), Node("TableD", "table"),
        ];
        var geometry = AreaCanvasLayout.Place(nodes, [Link("PayRequest", "PayService"), Link("RouteD", "TableD")], 1440, 3000, 3000);
        var drawn = WholeEdgeSelection.Visible(geometry.Edges, geometry.Nodes, focus: null);
        var headings = geometry.AreaBands ?? [];
        var request = geometry.Nodes.Single(n => string.Equals(n.Label, "PayRequest", StringComparison.Ordinal)).Rect;
        var service = geometry.Nodes.Single(n => string.Equals(n.Label, "PayService", StringComparison.Ordinal)).Rect;

        var pills = WholePillLayout.Place(geometry, drawn, focus: null, scale, words => WholePillPlacer.SizeOf(words, scale));

        // The setup is not vacuous: both links are drawn, a sub-group heading lies between the two Core nodes, and a label is drawn.
        Assert.Equal(2, drawn.Count);
        Assert.Contains(headings, b => b.Sub && b.Rect.Y >= request.Bottom && b.Rect.Bottom <= service.Y && b.Rect.X < request.Right && request.X < b.Rect.Right);
        Assert.Contains(headings, b => !b.Sub);
        Assert.NotEmpty(pills);
        foreach (var pill in pills)
        {
            var (width, height) = WholePillPlacer.SizeOf(pill.Style.Pill, scale);
            var rect = new WholeRect(pill.X - (width / 2), pill.Y - (height / 2), width, height);
            foreach (var heading in headings)
            {
                var what = heading.Sub ? "sub-group heading" : "area heading";
                Assert.False(rect.Intersects(heading.Rect), $"the \"{pill.Style.Pill}\" label at {Show(rect)} covers the {what} \"{heading.Title}\" at {Show(heading.Rect)} (zoom {scale.ToString(System.Globalization.CultureInfo.InvariantCulture)})");
            }

            Assert.DoesNotContain(geometry.Nodes, n => rect.Intersects(n.Rect));
        }
    }

    [Fact]
    public void A_label_whose_centre_place_lies_on_a_band_heading_slides_to_the_free_part_of_the_gap()
    {
        // Two nodes in two bands, one above the other: a 96 px gap (128 to 224) with the lower band's 24 px heading row on its middle (164 to 188).
        // Above the heading 36 px are free (128 to 164): a 20 px label and its 8 px to each side fit there.
        var from = new WholeRect(100, 100, 160, 28);
        var to = new WholeRect(100, 224, 160, 28);
        var heading = new WholeRect(0, 164, 400, WholeMapLayout.LaneLabel);
        List<WholeRect> obstacles = [from, to, heading];

        var placed = LinkLabelPlacer.Place(from, to, 42, 20, obstacles);

        Assert.True(placed.HasValue, $"the label is left out, but the gap between the nodes at {Show(from)} and {Show(to)} has 36 px free above the heading at {Show(heading)}: a 20 px label and its {Show(LinkLabelPlacer.Clearance)} px clearance fit there");
        var rect = placed.GetValueOrDefault();
        Assert.Equal((42d, 20d), (rect.Width, rect.Height));
        Assert.False(rect.Intersects(heading), $"the label at {Show(rect)} covers the heading at {Show(heading)}");
        Assert.False(rect.Intersects(from) || rect.Intersects(to), $"the label at {Show(rect)} covers a node ({Show(from)}, {Show(to)})");
        Assert.True(rect.Y >= from.Bottom && rect.Bottom <= to.Y, $"the label at {Show(rect)} does not lie between the nodes at {Show(from)} and {Show(to)}");
    }

    [Fact]
    public void A_label_is_left_out_when_no_part_of_the_gap_is_free()
    {
        var from = new WholeRect(100, 100, 160, 28);
        var to = new WholeRect(100, 224, 160, 28);
        var filled = new WholeRect(0, 128, 400, 96);   // an obstacle over the whole gap, 128 to 224

        var covered = LinkLabelPlacer.Place(from, to, 42, 20, [from, to, filled]);

        Assert.False(covered.HasValue, $"a label is drawn at {Show(covered.GetValueOrDefault())}, but the obstacle at {Show(filled)} fills the whole gap");

        // A 60 px gap (128 to 188) with the 24 px heading on its middle (146 to 170): 18 px are free on each side, less than the 20 px label.
        var near = new WholeRect(100, 188, 160, 28);
        var heading = new WholeRect(0, 146, 400, WholeMapLayout.LaneLabel);

        var squeezed = LinkLabelPlacer.Place(from, near, 42, 20, [from, near, heading]);

        Assert.False(squeezed.HasValue, $"a label is drawn at {Show(squeezed.GetValueOrDefault())}, but only 18 px are free on each side of the heading at {Show(heading)}");
    }

    private static string Show(WholeRect r) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({r.X:0.#}, {r.Y:0.#}, {r.Width:0.#} x {r.Height:0.#})");

    private static string Show(double value) => value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
}
