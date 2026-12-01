using Avalonia;
using Avalonia.Media;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Views.Context.Whole;

/// <summary>The whole map's sticky headers (<see cref="WholeMapCanvas"/>, continued, #4791): the column heading's backing and the title of the band under the stage top.</summary>
internal sealed partial class WholeMapCanvas
{
    /// <summary>The brush keys a stuck backing is filled with, bottom first (#4791): the stage's own fill, then the lane's, so it looks like the lane over the stage.</summary>
    internal IReadOnlyList<string> StuckBackingBrushKeys => Map is null ? [] : ["Brush.Canvas", "Brush.LaneFill"];

    /// <summary>The rows a stuck heading is painted over, across the lane's whole width (#4791).</summary>
    /// <param name="column">The column.</param>
    /// <returns>The backing rectangle: x 0 to the world's width, the strip's rows.</returns>
    internal Rect StuckBacking(AreaColumn column)
    {
        var strip = HeadingStrip(column);
        return ShownGeometry is { } geometry ? BackingRows(geometry, strip) : strip;
    }

    /// <summary>The band title row that sticks under the stuck heading, while the band runs past the stage top (#4791). The next lane pushes it up, like a sticky group header.</summary>
    /// <param name="band">The band.</param>
    /// <returns>The row; null when no heading is stuck, the stage top is not in the band, or the band's own title is still in view.</returns>
    internal Rect? StuckBandTitle(PlacedBand band)
    {
        ArgumentNullException.ThrowIfNull(band);
        if (ShownGeometry is not { } geometry || StuckStrip(geometry) is not { } strip)
        {
            return null;
        }

        var y = strip.Bottom;
        if (y < band.LaneTop || y >= band.LaneBottom)
        {
            return null;
        }

        var top = Math.Clamp(y, band.LaneTop, band.LaneBottom - WholeMapLayout.LaneLabel);
        return top > band.LaneTop ? new Rect(0, top, geometry.World.Width, WholeMapLayout.LaneLabel) : null;
    }

    // Whether a point of the world is on a heading that has left its column's top, or on the band title stuck under it: they cover the card under them, so the card gets no hover or click.
    // The stuck band title is not clickable for drill: the view model's lane-title test uses the title's fixed place.
    internal bool InStuckHeading(Point at) =>
        ShownGeometry is { } geometry
        && ((StuckStrip(geometry) is { } strip && BackingRows(geometry, strip).Contains(at))
            || geometry.Bands.Any(b => StuckBandTitle(b) is { } row && row.Contains(at)));

    private static Rect BackingRows(WholeMapGeometry geometry, Rect strip) => new(0, strip.Y, geometry.World.Width, strip.Height);

    // Every column has the same top and height, so all headings stick together: the first stuck one stands for them.
    private Rect? StuckStrip(WholeMapGeometry geometry)
    {
        foreach (var column in geometry.Columns)
        {
            var strip = HeadingStrip(column);
            if (strip.Y > column.Rect.Y)
            {
                return strip;
            }
        }

        return null;
    }

    // The stage fill, then the lane fill where a lane runs under the rows (a band gap has none); the lane's edge runs on over the rows with no break.
    private void DrawBacking(DrawingContext context, WholeMapGeometry geometry, Rect rows)
    {
        var keys = StuckBackingBrushKeys;
        context.DrawRectangle(Brush(keys[0]), pen: null, rows);
        var lane = Brush(keys[1]);
        var edge = new Pen(Brush("Brush.Hairline"), 1);
        foreach (var band in geometry.Bands)
        {
            var top = Math.Max(rows.Y, band.LaneTop);
            var bottom = Math.Min(rows.Bottom, band.LaneBottom);
            if (bottom <= top)
            {
                continue;
            }

            context.DrawRectangle(lane, pen: null, new Rect(rows.X, top, rows.Width, bottom - top));
            context.DrawLine(edge, new Point(rows.X, top), new Point(rows.X, bottom));
            context.DrawLine(edge, new Point(rows.Right, top), new Point(rows.Right, bottom));
        }
    }

    private void DrawStuckBand(DrawingContext context, WholeMapGeometry geometry)
    {
        foreach (var band in geometry.Bands)
        {
            if (StuckBandTitle(band) is not { } row)
            {
                continue;
            }

            DrawBacking(context, geometry, row);
            var title = LaneTitle(band, LaneTitleSize, Brush(BandAccent(band.Band)));
            context.DrawText(title, new Point(WholeMapLayout.Margin / 2, row.Y + 3));
            if (band.Meta.Length > 0)
            {
                context.DrawText(LaneMeta(geometry, band, title, LaneTitleSize, Brush("Brush.InkSubtle")), new Point(LaneMetaX(title), row.Y + 3));
            }

            return;
        }
    }
}
