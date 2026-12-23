using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>The bar over a screen: its first child is the way back, its second the title. The title is in the middle, or right after the button when large text leaves no room there.</summary>
internal sealed class NavPanel : Panel
#pragma warning restore MA0182
{
    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var (back, title) = (Children[0], Children[1]);
        back.Measure(availableSize);
        title.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - back.DesiredSize.Width)));
        return new Size(back.DesiredSize.Width + title.DesiredSize.Width, Math.Max(back.DesiredSize.Height, title.DesiredSize.Height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (back, title) = (Children[0], Children[1]);
        var side = back.DesiredSize.Width;
        var width = Math.Min(title.DesiredSize.Width, Math.Max(0, finalSize.Width - side));
        back.Arrange(new Rect(0, 0, side, finalSize.Height));
        title.Arrange(new Rect(Math.Min(Math.Max(side, (finalSize.Width - width) / 2), finalSize.Width - width), 0, width, finalSize.Height));
        return finalSize;
    }
}
