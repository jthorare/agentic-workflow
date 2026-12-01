using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Views.Context.Whole;

/// <summary>The whole map's single drawing pass (<see cref="WholeMapCanvas"/>, continued).</summary>
internal sealed partial class WholeMapCanvas
{
    private const double Radius = 6;
    private const double TextSize = 12;
    private const double AreaLabelSize = 16;
    private const double EdgeFade = 0.35;   // the mockup's faded edges while a node is hovered or pinned

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Map?.Shown is not { } geometry)
        {
            return;
        }

        var view = Viewport.Width > 0 ? new WholeRect(Viewport.X, Viewport.Y, Viewport.Width, Viewport.Height) : geometry.World;
        DrawLanes(context, geometry, view);
        if (geometry.Nodes.Count > 0 || geometry.Columns.Count > 0)
        {
            DrawNodeEdges(context, geometry, view);
            if (geometry.IsAreaCanvas)
            {
                DrawAreaBands(context, geometry, view);   // after the links, so no line runs through a heading
            }

            DrawNodes(context, geometry, view);
            DrawHeaders(context, geometry, view);   // after the cards, so a stuck heading covers what scrolls under it (#4633)
        }
    }

    // A highlight dims what is not linked to it, as far as it has faded.
    private double EdgeOpacity(PlacedEdge edge) => Touches(edge.From, edge.To) ? 1 : Faded(EdgeFade);

    private double NodeOpacity(string key) => Strength(key);

    /// <summary>
    /// The world rectangle a column's heading is drawn in now (#4633). It sits on the column's top edge, and sticks to the top of the part of the world on
    /// screen while the column runs past it, until the column's own bottom pushes it off. The canvas draws text, no control, so the frames tests ask here.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The strip: the column's width, as high as the layout's heading.</returns>
    internal Rect HeadingStrip(AreaColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        var top = column.Rect.Bottom - WholeMapLayout.HeaderHeight < column.Rect.Y
            ? column.Rect.Y
            : Math.Clamp(Viewport.Width > 0 ? Viewport.Y : column.Rect.Y, column.Rect.Y, column.Rect.Bottom - WholeMapLayout.HeaderHeight);
        return new Rect(column.Rect.X, top, column.Rect.Width, WholeMapLayout.HeaderHeight);
    }

    // Whether a point of the world is on a heading that has left its column's top: the strip covers the card under it, so the card gets no hover or click.
    internal bool InStuckHeading(Point at) =>
        Map?.Shown is { } geometry && geometry.Columns.Any(c => HeadingStrip(c) is var strip && strip.Y > c.Rect.Y && strip.Contains(at));

    /// <summary>The rows a stuck heading is painted over, for the whole lane (#4791). Stub: still the column's strip.</summary>
    /// <param name="column">The column.</param>
    /// <returns>The backing rectangle.</returns>
    internal Rect StuckBacking(AreaColumn column) => HeadingStrip(column);

    /// <summary>The brush keys a stuck backing is filled with, bottom first (#4791). Stub: the opaque surface fill.</summary>
    internal IReadOnlyList<string> StuckBackingBrushKeys => Map is null ? [] : ["Brush.Surface1"];

    /// <summary>The band title row that sticks under the stuck heading, when the band's own title has scrolled off (#4791). Stub: none.</summary>
    /// <param name="band">The band.</param>
    /// <returns>The row; null when the band's title is in view or no heading is stuck.</returns>
    internal Rect? StuckBandTitle(PlacedBand band) => band is not null && Viewport.Width < 0 ? new Rect(0, 0, 0, 0) : null;

    private void DrawHeaders(DrawingContext context, WholeMapGeometry geometry, WholeRect view)
    {
        var rule = new Pen(Brush("Brush.Hairline"), 1);
        var backing = Brush("Brush.Surface1");
        foreach (var column in geometry.Columns.Where(c => c.Rect.Intersects(view)))
        {
            var (colour, _) = WholePalette.For(column.AreaIndex);
            var strip = HeadingStrip(column);
            var stuck = strip.Y > column.Rect.Y;
            if (stuck)
            {
                context.DrawRectangle(backing, pen: null, strip);
            }

            context.DrawLine(rule, new Point(strip.X, strip.Bottom), new Point(strip.Right, strip.Bottom));
            var text = Text(column.Label, AreaLabelSize, Brush(PaletteKey(colour)), column.Rect.Width, bold: true);
            // The label sits on the header rule and grows up, so a label never runs over the first band's title (#1646); stuck, it stays inside its strip.
            var labelY = Math.Min(strip.Y, strip.Bottom - text.Height);
            context.DrawText(text, new Point(strip.X, stuck ? Math.Max(strip.Y, labelY) : labelY));
        }
    }

    private void DrawNodes(DrawingContext context, WholeMapGeometry geometry, WholeRect view)
    {
        var chip = Brush("Brush.Surface2");
        var ink = Brush("Brush.Ink");
        foreach (var node in geometry.Nodes.Where(n => n.Rect.Intersects(view)))
        {
            var (colour, _) = WholePalette.For(node.AreaIndex);
            var area = Brush(PaletteKey(colour));
            using (context.PushOpacity(NodeOpacity(node.Key)))
            {
                DrawKindChip(context, new KindChip(node, area, chip, ink, string.Equals(node.Key, _focus, StringComparison.Ordinal)));
            }
        }
    }

    private static bool Overlaps(WholeRect view, double x1, double y1, double x2, double y2) =>
        Math.Max(x1, x2) >= view.X && Math.Min(x1, x2) <= view.Right && Math.Max(y1, y2) >= view.Y && Math.Min(y1, y2) <= view.Bottom;

    private static string PaletteKey(int colour) => string.Create(CultureInfo.InvariantCulture, $"Brush.Area{colour + 1}");

    private static FormattedText Text(string text, double size, IBrush brush, double width, bool bold = false) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, bold ? FontWeight.SemiBold : FontWeight.Normal), size, brush)
        {
            MaxTextWidth = Math.Max(1, width),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };

    private IBrush Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;
}
