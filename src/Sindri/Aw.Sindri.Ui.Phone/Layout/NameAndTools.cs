using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// A name, and the buttons about it on its right, in one row: the buttons are never cut, and the name takes what is left. Where that is too little to say which
/// session it is, the buttons stand in a row of their own below the name.
/// </summary>
internal sealed class NameAndTools : Panel
#pragma warning restore MA0182
{
    private const double Gap = 8;

    /// <summary>The room that a first child other than a session's name needs, in ems of this row's text, or 0 when the buttons never leave its row.</summary>
    public static readonly StyledProperty<double> LeastProperty = AvaloniaProperty.Register<NameAndTools, double>(nameof(Least));

    // the height of the tools' own row, or 0 while they stand beside the name
    private double _below;

    static NameAndTools()
    {
        AffectsMeasure<NameAndTools>(LeastProperty);
    }

    /// <summary>Gets or sets the room that the first child needs beside the buttons, in ems of this row's text.</summary>
    public double Least
    {
        get => GetValue(LeastProperty);
        set => SetValue(LeastProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        InvalidateArrange();   // why: Avalonia keeps the old arrange when a new height alone measures this again and the row's own place stays
        var (name, side, height) = (Children[0], 0d, 0d);
        for (var i = 1; i < Children.Count; i++)
        {
            Children[i].Measure(availableSize);
            side += Side(Children[i]);
            height = Math.Max(height, Children[i].DesiredSize.Height);
        }

        var least = name is DotNameState row ? row.LeastWidth() : Least * TextElement.GetFontSize(this);
        _below = side > 0 && availableSize.Width - side < least ? height : 0;
        name.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - (_below > 0 ? 0 : side))));
        return _below > 0
            ? new Size(Math.Min(Math.Max(name.DesiredSize.Width, side), availableSize.Width), name.DesiredSize.Height + _below)
            : new Size(Math.Min(name.DesiredSize.Width + side, availableSize.Width), Math.Max(name.DesiredSize.Height, height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var right = finalSize.Width;
        var top = _below > 0 ? Math.Max(0, finalSize.Height - _below) : 0;
        for (var i = Children.Count - 1; i > 0; i--)
        {
            var tools = Children[i];
            tools.Arrange(new Rect(Math.Max(0, right - tools.DesiredSize.Width), top, tools.DesiredSize.Width, finalSize.Height - top));
            right -= Side(tools);
        }

        Children[0].Arrange(_below > 0 ? new Rect(0, 0, finalSize.Width, top) : new Rect(0, 0, Math.Max(0, right), finalSize.Height));
        return finalSize;
    }

    // why: a holder with nothing in it still asks for its margin, and that must not move the name
    private static double Side(Control tools) =>
        tools.DesiredSize.Width - tools.Margin.Left - tools.Margin.Right > 0 ? tools.DesiredSize.Width + Gap : 0;
}
