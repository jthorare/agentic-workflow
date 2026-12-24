using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// A name on the left and buttons on the right, in one row. When both don't fit, the buttons go under the name, which then has the whole width:
/// two computers must never look the same.
/// </summary>
internal sealed class NameRow : Panel
#pragma warning restore MA0182
{
    private const double Gap = 8;
    private bool _two;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var (name, buttons) = (Children[0], Children[1]);
        var free = new Size(double.PositiveInfinity, availableSize.Height);
        name.Measure(free);
        buttons.Measure(free);
        var side = buttons.DesiredSize.Width;
        var together = name.DesiredSize.Width + (side > 0 ? Gap + side : 0);
        _two = side > 0 && together > availableSize.Width;
        var width = new Size(availableSize.Width, availableSize.Height);
        name.Measure(width);
        buttons.Measure(width);
        var (first, second) = (name.DesiredSize, buttons.DesiredSize);
        return _two
            ? new Size(Math.Max(first.Width, second.Width), first.Height + Gap + second.Height)
            : new Size(Math.Min(together, availableSize.Width), Math.Max(first.Height, second.Height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (name, buttons) = (Children[0], Children[1]);
        var (first, second) = (name.DesiredSize, buttons.DesiredSize);
        var height = _two ? first.Height : finalSize.Height;
        name.Arrange(new Rect(0, 0, Math.Min(first.Width, finalSize.Width), height));
        buttons.Arrange(new Rect(Math.Max(0, finalSize.Width - second.Width), _two ? height + Gap : 0, second.Width, _two ? second.Height : finalSize.Height));
        return finalSize;
    }
}
