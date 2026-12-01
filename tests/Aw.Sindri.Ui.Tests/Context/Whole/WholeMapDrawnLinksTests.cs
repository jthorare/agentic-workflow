using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issue 4618: the count line's links number counts only links that have a line at rest, so a user can count the lines against it. A link has no line
/// when its two cards sit in different columns (drawn only for the hovered or pinned card) or side by side in one row (the line lies under both cards).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapDrawnLinksTests
{
    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    /// <summary>The links a geometry draws at rest, recounted without the code under test: same column, not one row, plus the area lines.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <returns>The count.</returns>
    internal static int RestingLinks(WholeMapGeometry geometry)
    {
        var area = geometry.Nodes.ToDictionary(n => n.Key, n => n.AreaIndex, StringComparer.Ordinal);
        return geometry.Edges.Count(e => area[e.From] == area[e.To] && Math.Abs(e.Y1 - e.Y2) >= 1) + geometry.AreaEdges.Sum(e => e.Count);
    }

    private static PlacedNode Node(string key, int area, double y) => new(key, key, "feature", area, new WholeRect(area * 300, y, 200, 40), Confirmed: true);

    private static PlacedEdge Edge(PlacedNode from, PlacedNode to) =>
        new(from.Key, to.Key, "part-of", Confirmed: true, from.Rect.CenterX, from.Rect.CenterY, to.Rect.CenterX, to.Rect.CenterY);

    private static Dictionary<string, PlacedNode> ByKey(params PlacedNode[] nodes) => nodes.ToDictionary(n => n.Key, StringComparer.Ordinal);

    [Fact]
    public void A_link_inside_one_column_on_two_rows_has_a_line()
    {
        PlacedNode a = Node("a", 0, 0), b = Node("b", 0, 100);

        Assert.True(WholeEdgeSelection.HasLine(Edge(a, b), ByKey(a, b)));
    }

    [Fact]
    public void A_link_between_two_columns_has_no_line_at_rest()
    {
        PlacedNode a = Node("a", 0, 0), c = Node("c", 1, 100);

        Assert.False(WholeEdgeSelection.HasLine(Edge(a, c), ByKey(a, c)));
    }

    [Fact]
    public void A_link_between_two_cards_on_one_row_has_no_line_because_it_lies_under_both()
    {
        PlacedNode a = Node("a", 0, 0), b = new("b", "b", "feature", 0, new WholeRect(216, 0, 200, 40), Confirmed: true);

        Assert.False(WholeEdgeSelection.HasLine(Edge(a, b), ByKey(a, b)));
    }

    [Fact]
    public void A_link_to_a_card_that_is_not_drawn_has_no_line()
    {
        PlacedNode a = Node("a", 0, 0), b = Node("b", 0, 100);

        Assert.False(WholeEdgeSelection.HasLine(Edge(a, b), ByKey(a)));
    }

    [Fact]
    public void The_canvas_draws_exactly_the_links_that_have_a_line_when_nothing_is_focused()
    {
        PlacedNode a = Node("a", 0, 0), b = Node("b", 0, 100), c = Node("c", 1, 100);
        PlacedNode[] nodes = [a, b, c];
        PlacedEdge[] edges = [Edge(a, b), Edge(b, c)];

        Assert.Equal([edges[0]], WholeEdgeSelection.Visible(edges, nodes, focus: null));
    }

    [Fact]
    public void A_search_for_Tab_groups_counts_the_four_lines_the_frame_shows()
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(WholeMapLayoutTests.Draft("nodes-small"));

        map.ApplySearch([new MapSearchHit("feature:tabs.tab-groups", "feature", "feature:tabs.tab-groups", Area: null)], hitAreas: [], zoomed: false);

        Assert.Equal("6 of 14 items · 4 of 15 links · built 1 Jan 2026 00:00", map.SizeText);
        Assert.Equal(4, WholeEdgeSelection.LinesDrawn(map.Shown!));
        Assert.Equal(4, RestingLinks(map.Shown!));
    }

    [Fact]
    public void With_no_search_the_links_number_leaves_out_the_links_that_draw_no_line()
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(WholeMapLayoutTests.Draft("nodes-small"));
        var geometry = map.Shown!;

        Assert.Equal(WholeEdgeSelection.LinesDrawn(geometry), RestingLinks(geometry));
        Assert.True(RestingLinks(geometry) <= 12);   // the 3 links between the two columns draw no line at rest; the same-row ones fewer still
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"14 items · {RestingLinks(geometry)} links · built"), map.SizeText, StringComparison.Ordinal);
    }
}
