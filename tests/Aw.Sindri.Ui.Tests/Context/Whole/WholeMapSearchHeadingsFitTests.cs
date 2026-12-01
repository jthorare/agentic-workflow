using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issues 4610 and 4633: while a search filters the whole map, the box the camera fits is the matches' own box in height, and as wide as the columns that
/// hold them. It does not reach up to the column headings: the canvas keeps a heading in view by drawing it at the top of the stage.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapSearchHeadingsFitTests
{
    private const string Match = "feature:tabs.tab-groups";

    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    private static WholeMapViewModel Show()
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(WholeMapLayoutTests.Draft("nodes-small"));
        return map;
    }

    [Fact]
    public void The_fit_after_a_search_is_the_cards_box_widened_to_their_columns()
    {
        var map = Show();
        var whole = map.Geometry!.Nodes.Count;

        map.ApplySearch([new MapSearchHit(Match, "feature", Match, Area: null)], hitAreas: [], zoomed: false);

        var shown = map.Shown!;
        Assert.InRange(shown.Nodes.Count, 1, whole - 1);
        Assert.NotEmpty(shown.Columns);
        Assert.True(map.FitBox.HasValue);
        var box = map.FitBox!.Value;
        var cards = shown.Nodes.Select(n => n.Rect).Concat(shown.Tiles.Select(t => t.Rect)).ToList();
        var broken = WholeMapFilteredBoxHeadingsTests.Breaks(shown, box, cards);
        Assert.True(broken.Length == 0, string.Create(CultureInfo.InvariantCulture, $"the fit box {box} breaks the rule: {broken}"));
        Assert.Equal(WholeZoomBox.Around(cards).Y, box.Y);
    }
}
