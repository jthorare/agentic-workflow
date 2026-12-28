using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>A name, and the buttons about it on its right, always in one row: the buttons are never cut, and the name takes what is left.</summary>
internal sealed class NameAndTools : Panel
#pragma warning restore MA0182
{
    private const double Gap = 8;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var (name, side, height) = (Children[0], 0d, 0d);
        for (var i = 1; i < Children.Count; i++)
        {
            Children[i].Measure(availableSize);
            side += Side(Children[i]);
            height = Math.Max(height, Children[i].DesiredSize.Height);
        }

        name.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - side)));
        return new Size(Math.Min(name.DesiredSize.Width + side, availableSize.Width), Math.Max(name.DesiredSize.Height, height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var right = finalSize.Width;
        for (var i = Children.Count - 1; i > 0; i--)
        {
            var tools = Children[i];
            tools.Arrange(new Rect(Math.Max(0, right - tools.DesiredSize.Width), 0, tools.DesiredSize.Width, finalSize.Height));
            right -= Side(tools);
        }

        Children[0].Arrange(new Rect(0, 0, Math.Max(0, right), finalSize.Height));
        return finalSize;
    }

    // why: a holder with nothing in it still asks for its margin, and that must not move the name
    private static double Side(Control tools) =>
        tools.DesiredSize.Width - tools.Margin.Left - tools.Margin.Right > 0 ? tools.DesiredSize.Width + Gap : 0;
}
