using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: UsageView.axaml places it, which the analyzer cannot see
/// <summary>
/// Three blocks: under each other in their order while it is narrow, and from <see cref="Wide"/> points on two columns of one width, the second block on the right and
/// the first over the third on the left. A block with nothing to show takes no gap.
/// </summary>
internal sealed class TwoColumns : Panel
#pragma warning restore MA0182
{
    /// <summary>The width from which there are two columns: the open phone's.</summary>
    internal const double Wide = 700;

    private const double Gap = 12;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var column = Column(availableSize.Width);
        foreach (var child in Children)
        {
            child.Measure(new Size(column, double.PositiveInfinity));
        }

        var height = Place(availableSize.Width, static (_, _) => { });
        return new Size(double.IsInfinity(availableSize.Width) ? Children.Max(static c => c.DesiredSize.Width) : availableSize.Width, height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        _ = Place(finalSize.Width, static (child, area) => child.Arrange(area));
        return finalSize;
    }

    private static bool IsWide(double width) => width >= Wide && !double.IsInfinity(width);

    private static double Column(double width) => IsWide(width) ? (width - Gap) / 2 : width;

    // Gives each block its place, and returns the height they take.
    private double Place(double width, Action<Control, Rect> put)
    {
        var (column, wide) = (Column(width), IsWide(width));
        double left = 0, right = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            var height = child.DesiredSize.Height;
            var onRight = wide && i == 1;
            ref var used = ref onRight ? ref right : ref left;
            var top = used > 0 && height > 0 ? used + Gap : used;
            put(child, new Rect(onRight ? column + Gap : 0, top, double.IsInfinity(column) ? child.DesiredSize.Width : column, height));
            used = top + height;
        }

        return Math.Max(left, right);
    }
}
