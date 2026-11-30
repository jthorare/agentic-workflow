using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issue 4610: while a search filters the whole map, the box the camera fits holds the heading strip of every column still drawn, so no column heading
/// is cut off at the top of the map. The strip is the column's top edge, as wide as the column and as high as the layout's heading.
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

    // Whether the box holds the whole of the other rectangle.
    private static bool Holds(WholeRect box, WholeRect inner) =>
        box.X <= inner.X && box.Y <= inner.Y && box.Right >= inner.Right && box.Bottom >= inner.Bottom;

    [Fact]
    public void The_fit_after_a_search_holds_every_column_heading()
    {
        var map = Show();
        var whole = map.Geometry!.Nodes.Count;

        map.ApplySearch([new MapSearchHit(Match, "feature", Match, Area: null)], hitAreas: [], zoomed: false);

        var shown = map.Shown!;
        Assert.InRange(shown.Nodes.Count, 1, whole - 1);
        Assert.NotEmpty(shown.Columns);
        Assert.True(map.FitBox.HasValue);
        var box = map.FitBox!.Value;
        Assert.All(shown.Columns, column =>
        {
            var heading = new WholeRect(column.Rect.X, column.Rect.Y, column.Rect.Width, WholeMapLayout.HeaderHeight);
            Assert.True(Holds(box, heading), string.Create(CultureInfo.InvariantCulture, $"the fit box {box} leaves out the heading strip {heading} of column {column.Key}: the box's top is {box.Y}, the heading's top is {heading.Y}"));
        });
    }
}
