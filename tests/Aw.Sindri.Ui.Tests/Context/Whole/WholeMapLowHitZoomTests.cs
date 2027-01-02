using System.Globalization;
using Avalonia;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issue 4633: a search hit, or a zoom on an answer, that sits low in a tall column must not zoom the map out to reach the column headings. The camera box
/// is the hit card's own box, so the zoom is the one the card alone would get, and the card is on the stage. A zoom on an answer also stays inside the
/// columns that hold the answer, not the span to a column that holds only a neighbour. The map has one column of 800 code cards (400 rows) and one
/// feature card in a second column, linked from the lowest code card.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapLowHitZoomTests
{
    private const string Hit = "code:f799";
    private const string TallArea = "feature:tall";
    private const string NeighbourArea = "area:unassigned";
    private const double Inflate = 24;   // what WholeMapView.OnZoomRequested adds per side

    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;
    private static readonly Size _stage = new(1000, 750);
    private static readonly ZoomRange _range = new(0.5, 2.0);

    private static WholeMapViewModel Show()
    {
        var areas = new List<WholeArea>
        {
            new(TallArea, "Tall", "trusted", 800, new Dictionary<string, int>(StringComparer.Ordinal), Unassigned: false),
            new(NeighbourArea, "Neighbour", "trusted", 1, new Dictionary<string, int>(StringComparer.Ordinal), Unassigned: true),
        };
        var nodes = Enumerable.Range(0, 800)
            .Select(i => new WholeNode("code:f" + i.ToString("000", CultureInfo.InvariantCulture), "Code " + i.ToString(CultureInfo.InvariantCulture), "code", TallArea, [], "trusted", "human", 1, Confirmed: true))
            .Append(new WholeNode("feature:next", "Next", "feature", NeighbourArea, [], "trusted", "human", 1, Confirmed: true))
            .ToList();
        var edges = new List<WholeEdge> { new(Hit, "feature:next", "part-of", "edge:low", "human", 1, Confirmed: true) };
        var draft = WholeMapLayoutTests.Draft("nodes-small") with { Areas = areas, AreaEdges = [], Nodes = nodes, Edges = edges };
        var map = new WholeMapViewModel(() => _utc);
        map.Show(draft);
        return map;
    }

    private static WholeRect HitRect(WholeMapViewModel map) => map.Geometry!.Nodes.Single(n => n.Key == Hit).Rect;

    private static ZoomView FitOf(WholeRect box) =>
        ZoomView.Fit(_stage, new Rect(box.X - Inflate, box.Y - Inflate, box.Width + (2 * Inflate), box.Height + (2 * Inflate)), _range);

    private static void AssertZoomsLikeACardBox(WholeMapViewModel map, WholeRect asked)
    {
        var card = HitRect(map);
        var got = FitOf(asked);
        var want = FitOf(WholeZoomBox.Around([card]));
        var (left, top) = ((card.X * got.Scale) + got.X, (card.Y * got.Scale) + got.Y);
        var (right, bottom) = (left + (card.Width * got.Scale), top + (card.Height * got.Scale));
        var where = string.Create(CultureInfo.InvariantCulture, $"scale {got.Scale:0.###} (a card box gives {want.Scale:0.###}); the hit card is at stage x {left:0}..{right:0}, y {top:0}..{bottom:0} of {_stage.Width:0} x {_stage.Height:0}; the asked box is {asked}");

        Assert.True(Math.Abs(got.Scale - want.Scale) < 1e-9, "the zoom is not the card box's: " + where);
        Assert.True(left >= 0 && top >= 0 && right <= _stage.Width && bottom <= _stage.Height, "the hit card is off the stage: " + where);
    }

    [Fact]
    public void A_search_hit_low_in_a_tall_column_zooms_like_a_card_box()
    {
        var map = Show();
        var asked = new List<WholeRect>();
        map.ZoomRequested += (_, e) => asked.Add(e.Value);

        map.ApplySearch([new MapSearchHit(Hit, "code", Hit, Area: null)], hitAreas: [], zoomed: false);

        AssertZoomsLikeACardBox(map, asked[^1]);
    }

    [Fact]
    public void A_zoom_on_an_answer_low_in_a_tall_column_zooms_like_a_card_box()
    {
        var map = Show();
        var asked = new List<WholeRect>();
        map.ZoomRequested += (_, e) => asked.Add(e.Value);

        Assert.True(map.Zoom([Hit]));

        AssertZoomsLikeACardBox(map, asked[^1]);
    }

    [Fact]
    public void A_zoom_on_an_answer_stays_inside_the_columns_that_hold_it()
    {
        var map = Show();
        var asked = new List<WholeRect>();
        map.ZoomRequested += (_, e) => asked.Add(e.Value);

        Assert.True(map.Zoom([Hit]));

        var columns = map.Shown!.Columns;
        var neighbour = columns.Single(c => c.Key == NeighbourArea);
        Assert.True(columns.Single(c => c.Key == TallArea).Rect.X < neighbour.Rect.X, "the neighbour's column is drawn right of the tall one");
        var box = asked[^1];
        Assert.True(box.Right < neighbour.Rect.X, string.Create(CultureInfo.InvariantCulture, $"the box {box} reaches the column that holds only a neighbour, at x {neighbour.Rect.X}"));
    }
}
