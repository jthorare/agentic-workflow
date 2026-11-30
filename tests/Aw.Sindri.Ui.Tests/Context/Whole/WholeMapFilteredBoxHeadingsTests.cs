using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issue 4610, the class: a camera box built from the cards alone leaves out what the canvas draws above them. However a filter is set (a search, a zoom
/// on an answer, a drill into a band), every box the whole map hands the canvas (the fit box and each zoom request) holds the heading strip of every
/// column still drawn. The expected strips come from what is drawn, over every node of each layout draft, not from pinned numbers.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapFilteredBoxHeadingsTests
{
    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    // The map on a draft, with every box it asks the camera for collected.
    private static (WholeMapViewModel Map, List<WholeRect> Asked) Show(string draft)
    {
        var map = new WholeMapViewModel(() => _utc);
        var asked = new List<WholeRect>();
        map.ZoomRequested += (_, e) => asked.Add(e.Value);
        map.Show(WholeMapLayoutTests.Draft(draft));
        return (map, asked);
    }

    /// <summary>The keys of the drawn columns whose heading strip a box leaves out, in part or in whole.</summary>
    /// <param name="shown">What is drawn.</param>
    /// <param name="box">The box the camera gets.</param>
    /// <returns>The columns' keys; empty when the box holds every heading.</returns>
    internal static IReadOnlyList<string> LeftOut(WholeMapGeometry shown, WholeRect box) =>
        [.. shown.Columns
            .Where(c => box.X > c.Rect.X || box.Y > c.Rect.Y || box.Right < c.Rect.Right || box.Bottom < c.Rect.Y + WholeMapLayout.HeaderHeight)
            .Select(c => c.Key)];

    // Every box the map hands the canvas now: the fit box and the zoom requests so far.
    private static void HoldsEveryHeading(WholeMapViewModel map, IReadOnlyList<WholeRect> asked, string how)
    {
        var shown = map.Shown!;
        Assert.True(map.FitBox.HasValue);
        foreach (var box in (WholeRect[])[map.FitBox!.Value, .. asked])
        {
            var cut = string.Join(", ", LeftOut(shown, box));
            Assert.True(cut.Length == 0, string.Create(CultureInfo.InvariantCulture, $"{how}: the box {box} leaves out the heading of {cut}"));
        }
    }

    [Theory]
    [InlineData("nodes-small")]
    [InlineData("area-open")]
    [InlineData("concept-open")]
    [InlineData("concept-area-open")]
    public void A_search_on_any_item_keeps_every_drawn_column_heading_in_each_box(string draft)
    {
        var keys = Show(draft).Map.Geometry!.Nodes.Select(n => n.Key).ToList();
        Assert.NotEmpty(keys);

        foreach (var key in keys)
        {
            var (map, asked) = Show(draft);

            map.ApplySearch([new MapSearchHit(key, "feature", key, Area: null)], hitAreas: [], zoomed: false);

            Assert.NotEmpty(map.Shown!.Columns);
            _ = Assert.Single(asked);
            HoldsEveryHeading(map, asked, string.Create(CultureInfo.InvariantCulture, $"{draft}, a search on {key}"));
        }
    }

    [Theory]
    [InlineData("nodes-small")]
    [InlineData("area-open")]
    [InlineData("concept-open")]
    [InlineData("concept-area-open")]
    public void A_zoom_on_any_item_keeps_every_drawn_column_heading_in_each_box(string draft)
    {
        var keys = Show(draft).Map.Geometry!.Nodes.Select(n => n.Key).ToList();
        Assert.NotEmpty(keys);

        foreach (var key in keys)
        {
            var (map, asked) = Show(draft);

            Assert.True(map.Zoom([key]));

            Assert.NotEmpty(map.Shown!.Columns);
            _ = Assert.Single(asked);
            HoldsEveryHeading(map, asked, string.Create(CultureInfo.InvariantCulture, $"{draft}, a zoom on {key}"));
        }
    }

    [Theory]
    [InlineData("nodes-small")]
    [InlineData("concept-open")]
    public void A_drill_into_any_band_keeps_every_drawn_column_heading_in_the_fit_box(string draft)
    {
        var map = new WholeMapViewModel(() => _utc);
        map.EnterConcept("Tab groups");
        map.Show(WholeMapLayoutTests.Draft(draft));
        var bands = map.Geometry!.Bands.Select(b => b.Band).Distinct().ToList();
        Assert.NotEmpty(bands);

        foreach (var band in bands)
        {
            map.DrillInto(band);

            Assert.True(map.IsDrilled);
            HoldsEveryHeading(map, [], string.Create(CultureInfo.InvariantCulture, $"{draft}, a drill into {band}"));
            Assert.True(map.ExitDrill());
        }
    }

    [Fact]
    public void With_no_filter_the_fit_is_the_whole_world_which_holds_every_heading()
    {
        var (map, asked) = Show("nodes-small");

        Assert.Equal(map.Geometry!.World, map.FitBox);
        Assert.NotEmpty(map.Shown!.Columns);
        HoldsEveryHeading(map, asked, "nodes-small, no filter");
    }
}
