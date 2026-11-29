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

            DrawHeaders(context, geometry, view);
            DrawNodes(context, geometry, view);
        }
    }

    // A highlight dims what is not linked to it, as far as it has faded.
    private double EdgeOpacity(PlacedEdge edge) => Touches(edge.From, edge.To) ? 1 : Faded(EdgeFade);

    private double NodeOpacity(string key) => Strength(key);

    private void DrawHeaders(DrawingContext context, WholeMapGeometry geometry, WholeRect view)
    {
        var rule = new Pen(Brush("Brush.Hairline"), 1);
        foreach (var column in geometry.Columns.Where(c => c.Rect.Intersects(view)))
        {
            var (colour, _) = WholePalette.For(column.AreaIndex);
            context.DrawLine(rule, new Point(column.Rect.X, column.Rect.Y + WholeMapLayout.HeaderHeight), new Point(column.Rect.Right, column.Rect.Y + WholeMapLayout.HeaderHeight));
            var text = Text(column.Label, AreaLabelSize, Brush(PaletteKey(colour)), column.Rect.Width, bold: true);
            // The label sits on the header rule and grows up, so a label never runs over the first band's title (#1646).
            var labelY = Math.Min(column.Rect.Y, column.Rect.Y + WholeMapLayout.HeaderHeight - text.Height);
            context.DrawText(text, new Point(column.Rect.X, labelY));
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
