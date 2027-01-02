using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The answers of one question: side by side in equal columns when there are at most three and each one's words fit at the text size now, else one under the other. The order stays.</summary>
internal sealed class AnswerRow : Panel
{
    private const double Gap = 8;

    private bool _side;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var widest = 0.0;
        foreach (var child in Children)
        {
            child.Measure(Size.Infinity);
            widest = Math.Max(widest, child.DesiredSize.Width);
        }

        var column = Column(availableSize.Width);
        _side = Children.Count <= 3 && widest <= column;
        var (width, height) = (0.0, 0.0);
        foreach (var child in Children)
        {
            child.Classes.Set("stacked", !_side);   // why: words of several lines read from the left, and short ones side by side from the middle
            child.Measure(new Size(_side ? column : availableSize.Width, double.PositiveInfinity));
            width = Math.Max(width, child.DesiredSize.Width);
            height = _side ? Math.Max(height, child.DesiredSize.Height) : height + child.DesiredSize.Height + (height > 0 ? Gap : 0);
        }

        return new Size(width, height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var at = 0.0;
        var column = Column(finalSize.Width);
        foreach (var child in Children)
        {
            var box = _side ? new Rect(at, 0, column, finalSize.Height) : new Rect(0, at, finalSize.Width, child.DesiredSize.Height);
            child.Arrange(box);
            at += (_side ? box.Width : box.Height) + Gap;
        }

        return finalSize;
    }

    // why: whole points, or rounding puts the last button's edge outside
    private double Column(double width) => Math.Floor(Math.Max(0, width - (Gap * (Children.Count - 1))) / Math.Max(1, Children.Count));
}
