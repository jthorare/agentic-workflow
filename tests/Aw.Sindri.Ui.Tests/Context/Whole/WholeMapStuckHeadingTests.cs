using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.Views.Context.Whole;
using ApiMap = Aw.Sindri.Contracts.Context.WholeMapView;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// Issue 4791: a column heading stuck to the stage top is drawn like the lane under it (as wide, the same fills), the title of the band the stage top is
/// in sticks under it, a click or hover on either does not reach the cards under them, and a click on a stuck heading lets a pinned node go.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class WholeMapStuckHeadingTests
{
    private const string TallArea = "feature:tall";
    private const string NeighbourArea = "area:unassigned";
    private const double Eps = 1e-6;

    private static Task<T> OnUi<T>(Func<T> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(WholeMapStuckHeadingTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);

    private static string S(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static string I(int i) => i.ToString("000", CultureInfo.InvariantCulture);

    // 59 code cards in one column and one feature card in a second: a whole map of 60 opens as columns, and the code band is tall.
    private static ApiMap Tall()
    {
        List<WholeArea> areas =
        [
            new(TallArea, "Tall", "trusted", 59, new Dictionary<string, int>(StringComparer.Ordinal), Unassigned: false),
            new(NeighbourArea, "Neighbour", "trusted", 1, new Dictionary<string, int>(StringComparer.Ordinal), Unassigned: true),
        ];
        List<WholeNode> nodes =
        [
            .. Enumerable.Range(0, 59).Select(i => new WholeNode("code:f" + I(i), "Code " + I(i), "code", TallArea, [], "trusted", "human", 1, Confirmed: true)),
            new WholeNode("feature:next", "Next", "feature", NeighbourArea, [], "trusted", "human", 1, Confirmed: true),
        ];
        return WholeMapLayoutTests.Draft("nodes-small") with { Areas = areas, AreaEdges = [], Nodes = nodes, Edges = [] };
    }

    private sealed record Scene(WholeMapViewModel Map, WholeMapCanvas Canvas, WholeMapGeometry Shown, AreaColumn Column, PlacedBand Band);

    private static Scene Open(Func<WholeMapGeometry, AreaColumn, PlacedBand, double> viewportTop)
    {
        var map = new WholeMapViewModel(() => TimeZoneInfo.Utc);
        map.Show(Tall());
        var shown = map.Shown ?? throw new InvalidOperationException("no geometry shown");
        var column = shown.Columns.First(c => string.Equals(c.Key, TallArea, StringComparison.Ordinal));
        var band = shown.Bands.OrderByDescending(b => b.LaneBottom - b.LaneTop).First();
        var canvas = new WholeMapCanvas { Map = map, Viewport = new Rect(0, viewportTop(shown, column, band), shown.World.Width, 400) };
        return new Scene(map, canvas, shown, column, band);
    }

    private static readonly Func<WholeMapGeometry, AreaColumn, PlacedBand, double> _insideBand = static (_, _, band) => band.LaneTop + 200;

    private static readonly Func<WholeMapGeometry, AreaColumn, PlacedBand, double> _nearBandEnd = static (_, _, band) => band.LaneBottom - 40;

    private static readonly Func<WholeMapGeometry, AreaColumn, PlacedBand, double> _atTop = static (_, _, _) => 0;

    [Fact]
    public async Task Stuck_backing_spans_the_lane()
    {
        var (backing, strip, width) = await OnUi(() =>
        {
            var scene = Open(_insideBand);
            return (scene.Canvas.StuckBacking(scene.Column), scene.Canvas.HeadingStrip(scene.Column), scene.Shown.World.Width);
        });

        Assert.True(Math.Abs(backing.X) < Eps, S($"the backing starts at x={backing.X}, not at the lane's 0"));
        Assert.True(Math.Abs(backing.Width - width) < Eps, S($"the backing is {backing.Width} wide, the lane is {width}"));
        Assert.True(Math.Abs(backing.Y - strip.Y) < Eps && Math.Abs(backing.Height - strip.Height) < Eps, S($"the backing rows {backing} are not the strip's {strip}"));
    }

    [Fact]
    public async Task Stuck_backing_is_the_stage_fill_under_the_lane_fill()
    {
        var keys = await OnUi(() => Open(_insideBand).Canvas.StuckBackingBrushKeys);

        Assert.True(keys.SequenceEqual(["Brush.Canvas", "Brush.LaneFill"], StringComparer.Ordinal), "the backing is filled with " + string.Join(", ", keys) + ", not the stage fill then the lane fill");
    }

    [Fact]
    public async Task Band_title_sticks_under_the_heading_when_the_band_runs_past_the_stage_top()
    {
        var (title, strip, width) = await OnUi(() =>
        {
            var scene = Open(_insideBand);
            return (scene.Canvas.StuckBandTitle(scene.Band), scene.Canvas.HeadingStrip(scene.Column), scene.Shown.World.Width);
        });

        Assert.True(title is not null, "no stuck band title while the stage top is inside the band");
        var row = title.GetValueOrDefault();
        Assert.True(Math.Abs(row.Y - strip.Bottom) < Eps, S($"the band title row {row} is not under the heading strip {strip}"));
        Assert.True(Math.Abs(row.X) < Eps && Math.Abs(row.Width - width) < Eps, S($"the band title row {row} is not as wide as the lane"));
        Assert.True(Math.Abs(row.Height - WholeMapLayout.LaneLabel) < Eps, S($"the band title row is {row.Height} high, not {WholeMapLayout.LaneLabel}"));
    }

    [Fact]
    public async Task Band_title_stays_in_place_while_its_own_title_is_in_view()
    {
        var title = await OnUi(() =>
        {
            var scene = Open(_atTop);
            return scene.Canvas.StuckBandTitle(scene.Band);
        });

        Assert.True(title is null, S($"the band title is stuck at {title} while the stage top is above the band"));
    }

    [Fact]
    public async Task Band_title_is_pushed_off_by_the_lane_end()
    {
        var (title, laneBottom) = await OnUi(() =>
        {
            var scene = Open(_nearBandEnd);
            return (scene.Canvas.StuckBandTitle(scene.Band), scene.Band.LaneBottom);
        });

        Assert.True(title is not null, "no stuck band title near the lane's end");
        Assert.True(Math.Abs(title.GetValueOrDefault().Y - (laneBottom - WholeMapLayout.LaneLabel)) < Eps, S($"the title row {title} is not pushed up to {laneBottom - WholeMapLayout.LaneLabel}"));
    }

    [Fact]
    public async Task Heading_strip_of_a_column_above_the_viewport_sits_at_its_last_position()
    {
        var (strip, column) = await OnUi(() =>
        {
            var scene = Open(static (shown, _, _) => shown.World.Height + 5000);
            return (scene.Canvas.HeadingStrip(scene.Column), scene.Column);
        });

        Assert.True(Math.Abs(strip.Y - (column.Rect.Bottom - WholeMapLayout.HeaderHeight)) < Eps, S($"the strip is at y={strip.Y}, not at the column's last position"));
    }

    [Fact]
    public async Task Heading_strip_of_a_column_shorter_than_the_strip_stays_at_its_top()
    {
        var (strip, tinyColumn) = await OnUi(() =>
        {
            var scene = Open(_insideBand);
            var tiny = scene.Column with { Rect = new WholeRect(scene.Column.Rect.X, scene.Column.Rect.Y, scene.Column.Rect.Width, WholeMapLayout.HeaderHeight / 2) };
            return (scene.Canvas.HeadingStrip(tiny), tiny);
        });

        Assert.True(Math.Abs(strip.Y - tinyColumn.Rect.Y) < Eps, S($"the strip is at y={strip.Y}, not at the column's top {tinyColumn.Rect.Y}"));
    }

    [Fact]
    public async Task Heading_strip_with_no_viewport_sits_at_its_top()
    {
        var (strip, column) = await OnUi(() =>
        {
            var scene = Open(_atTop);
            scene.Canvas.Viewport = default;
            return (scene.Canvas.HeadingStrip(scene.Column), scene.Column);
        });

        Assert.True(Math.Abs(strip.Y - column.Rect.Y) < Eps, S($"the strip is at y={strip.Y}, not at the column's top {column.Rect.Y}"));
    }

    [Fact]
    public async Task Stuck_heading_and_stuck_band_title_cover_the_cards_under_them_and_a_resting_heading_does_not()
    {
        var (overStrip, overTitle, resting) = await OnUi(() =>
        {
            var scene = Open(_insideBand);
            var strip = scene.Canvas.HeadingStrip(scene.Column);
            var title = scene.Canvas.StuckBandTitle(scene.Band).GetValueOrDefault();
            var rest = new Point(scene.Column.Rect.X + 5, scene.Column.Rect.Y + 5);
            return (scene.Canvas.InStuckHeading(new Point(strip.Center.X, strip.Center.Y)), scene.Canvas.InStuckHeading(title.Center), scene.Canvas.InStuckHeading(rest));
        });

        Assert.True(overStrip, "a point on a stuck strip is not in the stuck heading");
        Assert.True(overTitle, "a point on the stuck band title row is not in the stuck heading");
        Assert.False(resting, "a point on the resting heading place counts as stuck");
    }

    [Fact]
    public async Task Click_on_a_stuck_strip_clears_a_pinned_node()
    {
        var (before, after) = await OnUi(() =>
        {
            var scene = Open(_insideBand);
            var viewTop = scene.Canvas.Viewport.Y;
            var card = scene.Shown.Nodes.First(n => n.Rect.Y > viewTop + WholeMapLayout.HeaderHeight + (2 * WholeMapLayout.LaneLabel) + 20).Rect;
            scene.Map.PointerClicked(card.CenterX, card.CenterY);
            var pinnedBefore = scene.Map.Pinned;
            var strip = scene.Canvas.HeadingStrip(scene.Column);
            scene.Canvas.Click(strip.Center);
            return (pinnedBefore, scene.Map.Pinned);
        });

        Assert.True(before is not null, "the card was not pinned by its click");
        Assert.True(after is null, "a click on the stuck strip left " + after + " pinned");
    }

    [Fact]
    public async Task BoxAround_keeps_the_box_when_a_card_is_in_no_column()
    {
        var (box, whole) = await OnUi(() =>
        {
            var scene = Open(_atTop);
            var inColumn = scene.Shown.Nodes.First(n => string.Equals(n.Key, "code:f000", StringComparison.Ordinal)).Rect;
            var stray = new WholeRect(-400, inColumn.Y, inColumn.Width, inColumn.Height);
            WholeRect[] cards = [inColumn, stray];
            return (WholeMapFilter.BoxAround(scene.Shown, cards), WholeZoomBox.Around(cards));
        });

        Assert.True(Math.Abs(box.X - whole.X) < Eps && Math.Abs(box.Right - whole.Right) < Eps, S($"the box {box.X}..{box.Right} was cut to the columns; the cards' box is {whole.X}..{whole.Right}"));
    }
}
