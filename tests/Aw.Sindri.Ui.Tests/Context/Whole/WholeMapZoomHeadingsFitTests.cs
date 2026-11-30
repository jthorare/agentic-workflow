using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issue 4610, the zoom requests: the box the map asks the camera to ease to, after a search and for a zoom on an answer, holds the heading strip of
/// every column still drawn. The hit is the lowest card of the map, the one furthest from the headings.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapZoomHeadingsFitTests
{
    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    private static WholeMapViewModel Show()
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(WholeMapLayoutTests.Draft("nodes-small"));
        return map;
    }

    // The card furthest below the headings: the box round it alone starts under them.
    private static PlacedNode Lowest(WholeMapViewModel map)
    {
        var node = map.Geometry!.Nodes.MaxBy(n => n.Rect.Y)!;
        Assert.True(WholeZoomBox.Around([node.Rect]).Y > map.Geometry.Columns[0].Rect.Y);
        return node;
    }

    private static void HoldsEveryHeading(WholeMapViewModel map, WholeRect box)
    {
        var shown = map.Shown!;
        Assert.NotEmpty(shown.Columns);
        var cut = string.Join(", ", WholeMapFilteredBoxHeadingsTests.LeftOut(shown, box));
        Assert.True(cut.Length == 0, string.Create(CultureInfo.InvariantCulture, $"the zoom box {box} leaves out the heading of {cut}"));
    }

    [Fact]
    public void A_zoom_on_an_answer_asks_for_a_box_that_holds_every_drawn_column_heading()
    {
        var map = Show();
        var hit = Lowest(map);
        var asked = new List<WholeRect>();
        map.ZoomRequested += (_, e) => asked.Add(e.Value);

        Assert.True(map.Zoom([hit.Key]));

        var box = Assert.Single(asked);
        HoldsEveryHeading(map, box);
        Assert.True(box.Bottom >= hit.Rect.Bottom + WholeZoomBox.Padding);   // the card keeps its padding
    }

    [Fact]
    public void A_search_asks_for_a_box_that_holds_every_drawn_column_heading()
    {
        var map = Show();
        var hit = Lowest(map);
        var asked = new List<WholeRect>();
        map.ZoomRequested += (_, e) => asked.Add(e.Value);

        map.ApplySearch([new MapSearchHit(hit.Key, "feature", hit.Key, Area: null)], hitAreas: [], zoomed: false);

        var box = Assert.Single(asked);
        HoldsEveryHeading(map, box);
        Assert.True(box.Bottom >= hit.Rect.Bottom + WholeZoomBox.Padding);
    }

    [Fact]
    public void The_fit_box_and_the_zoom_request_come_from_the_same_rule()
    {
        var map = Show();
        var hit = Lowest(map);

        Assert.True(map.Zoom([hit.Key]));

        var shown = map.Shown!;
        Assert.Equal(WholeMapFilter.BoxAround(shown, [.. shown.Nodes.Select(n => n.Rect)]), map.FitBox);
        Assert.Equal(default, WholeMapFilter.BoxAround(shown, []));
    }
}
