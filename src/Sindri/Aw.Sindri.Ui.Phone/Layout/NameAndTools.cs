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
        var (name, tools) = (Children[0], Children[1]);
        tools.Measure(availableSize);
        var side = Side(tools);
        name.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - side)));
        return new Size(Math.Min(name.DesiredSize.Width + side, availableSize.Width), Math.Max(name.DesiredSize.Height, tools.DesiredSize.Height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (name, tools) = (Children[0], Children[1]);
        name.Arrange(new Rect(0, 0, Math.Max(0, finalSize.Width - Side(tools)), finalSize.Height));
        tools.Arrange(new Rect(Math.Max(0, finalSize.Width - tools.DesiredSize.Width), 0, tools.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }

    // why: a holder with nothing in it still asks for its margin, and that must not move the name
    private static double Side(Control tools) =>
        tools.DesiredSize.Width - tools.Margin.Left - tools.Margin.Right > 0 ? tools.DesiredSize.Width + Gap : 0;
}
