using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issues 4610 and 4633, the zoom requests: the box the map asks the camera to ease to, after a search and for a zoom on an answer, has the cards' own top
/// and bottom, however far the headings are above them, and its sides reach only the columns that hold the cards. The hit is the lowest card of the map,
/// the one furthest from the headings.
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

    private static void IsTheCardsBox(WholeMapViewModel map, WholeRect box, PlacedNode hit)
    {
        Assert.NotEmpty(map.Shown!.Columns);
        var broken = WholeMapFilteredBoxHeadingsTests.Breaks(map.Shown, box, [hit.Rect]);
        Assert.True(broken.Length == 0, $"the zoom box {box} breaks the rule: {broken}");
        Assert.True(box.Bottom >= hit.Rect.Bottom + WholeZoomBox.Padding);   // the card keeps its padding
    }

    [Fact]
    public void A_zoom_on_an_answer_asks_for_the_cards_box_not_one_reaching_the_headings()
    {
        var map = Show();
        var hit = Lowest(map);
        var asked = new List<WholeRect>();
        map.ZoomRequested += (_, e) => asked.Add(e.Value);

        Assert.True(map.Zoom([hit.Key]));

        IsTheCardsBox(map, Assert.Single(asked), hit);
    }

    [Fact]
    public void A_search_asks_for_the_cards_box_not_one_reaching_the_headings()
    {
        var map = Show();
        var hit = Lowest(map);
        var asked = new List<WholeRect>();
        map.ZoomRequested += (_, e) => asked.Add(e.Value);

        map.ApplySearch([new MapSearchHit(hit.Key, "feature", hit.Key, Area: null)], hitAreas: [], zoomed: false);

        IsTheCardsBox(map, Assert.Single(asked), hit);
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
