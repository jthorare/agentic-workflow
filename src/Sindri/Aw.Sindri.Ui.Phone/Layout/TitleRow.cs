using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: HomeView.axaml places it, which the analyzer cannot see
/// <summary>
/// A tab's head, its five children in reading order: the tab's name, the computer, the buttons on the name's row, and the buttons about
/// the computer, then More. The computer buttons stand on the second row, so they never move. The computer stands left of the name when its whole name
/// fits there and the name's row has no buttons; else it is on the second row too, and under those buttons where both don't fit one row.
/// So with a long name or very large text the computer is on the third row on the Mate, and right under the name elsewhere: the price of
/// buttons that never move.
/// </summary>
internal sealed class TitleRow : Panel
#pragma warning restore MA0182
{
    private const double Gap = 8;
    private const double Side = 16;
    private const double Air = 8;
    private const double Below = 12;
    private const double Touch = 44;

    // why: "Hide keyboard" lies over the row's right end while a message is typed, and the row must not change as it shows
    private const double End = 52;

    private double MoreWidth => Children[4].DesiredSize.Width;

    private bool _up;
    private bool _stacked;
    private double _row;

    /// <summary>Whether the tab that shows has buttons for the name's row, shown at the moment or not.</summary>
    public static readonly StyledProperty<bool> HasToolsProperty = AvaloniaProperty.Register<TitleRow, bool>(nameof(HasTools));

    /// <summary>The name that shows. Another name can leave its holder as wide as before, so this is what places it anew.</summary>
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<TitleRow, string?>(nameof(Title));

    static TitleRow()
    {
        AffectsArrange<TitleRow>(TitleProperty);
        AffectsMeasure<TitleRow>(HasToolsProperty);
    }

    /// <summary>Gets or sets a value indicating whether the tab that shows has buttons for the name's row.</summary>
    public bool HasTools
    {
        get => GetValue(HasToolsProperty);
        set => SetValue(HasToolsProperty, value);
    }

    /// <summary>Gets or sets the name that shows.</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        InvalidateArrange();   // why: Avalonia keeps the old arrange when a new height alone measures this again and the row's own place stays
        var (title, computer, tools, buttons) = (Children[0], Children[1], Children[2], Children[3]);
        var free = new Size(double.PositiveInfinity, availableSize.Height);
        title.Measure(free);
        computer.Measure(free);
        buttons.Measure(free);
        Children[4].Measure(free);
        tools.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - MoreWidth)));   // why: they choose their words by the row's width

        var width = availableSize.Width;
        var room = width - Side - Gap - title.DesiredSize.Width - Gap - Math.Max(End, MoreWidth);
        _up = !HasTools && room >= computer.DesiredSize.Width;
        return new Size(width, _up ? Beside(width) : Under(availableSize));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_up)
        {
            ArrangeBeside(finalSize.Width);
        }
        else
        {
            ArrangeUnder(finalSize.Width);
        }

        Children[4].Arrange(new Rect(Math.Max(0, finalSize.Width - MoreWidth), 0, MoreWidth, _row));
        return finalSize;
    }

    // why: a holder with nothing in it still asks for its margin
    private static double Taken(Control control) =>
        control.DesiredSize.Width - control.Margin.Left - control.Margin.Right > 0 ? control.DesiredSize.Width : 0;

    private double Beside(double width)
    {
        var (title, computer, buttons) = (Children[0], Children[1], Children[3]);
        _row = Math.Max(Touch, Math.Max(computer.DesiredSize.Height, title.DesiredSize.Height));
        if (Taken(buttons) > 0)
        {
            buttons.Measure(new Size(Math.Max(0, width - (2 * Side)), double.PositiveInfinity));
            return _row + buttons.DesiredSize.Height + Below;
        }

        return computer.DesiredSize.Height > 0 ? _row + Air : _row;
    }

    private double Under(Size available)
    {
        var (title, computer, tools, buttons) = (Children[0], Children[1], Children[2], Children[3]);
        var side = MoreWidth + (Taken(tools) > 0 ? Taken(tools) + Gap : 0);
        title.Measure(available.WithWidth(Math.Max(0, available.Width - side)));
        _row = Math.Max(Touch, Math.Max(title.DesiredSize.Height, tools.DesiredSize.Height));

        var inner = Math.Max(0, available.Width - (2 * Side));
        _stacked = Taken(buttons) > 0 && computer.DesiredSize.Width + Gap + buttons.DesiredSize.Width > inner;
        computer.Measure(available.WithWidth(inner));
        buttons.Measure(available.WithWidth(inner));
        var (first, second) = (computer.DesiredSize.Height, buttons.DesiredSize.Height);
        var under = _stacked ? second + Gap + first : Math.Max(first, second);
        return under > 0 ? _row + under + Below : _row;
    }

    private void ArrangeBeside(double width)
    {
        var (title, computer, tools, buttons) = (Children[0], Children[1], Children[2], Children[3]);
        var (chip, name, set) = (computer.DesiredSize, title.DesiredSize, buttons.DesiredSize);
        computer.Arrange(new Rect(Side, (_row - chip.Height) / 2, chip.Width, chip.Height));
        tools.Arrange(new Rect(width, 0, 0, _row));   // why: there are none here

        buttons.Arrange(new Rect(Math.Max(Side, width - Side - set.Width), _row, set.Width, set.Height));

        title.Arrange(Centred(name.Width, chip.Width > 0 ? Side + chip.Width + Gap : 0, width - Math.Max(End, MoreWidth), width));
    }

    // The name keeps the middle of the row, and makes way for what would lie on it. Its holder is as wide as the widest tab's name, and that empty room
    // may lie over the computer: it draws nothing and takes no tap. Counted as the name, it would push a short name off the middle.
    private Rect Centred(double holder, double left, double right, double width)
    {
        var word = Math.Min(holder, Word());
        var start = Math.Clamp((width - word) / 2, left, Math.Max(left, right - word));
        return new Rect(start - ((holder - word) / 2), 0, holder, _row);
    }

    private double Word() => Children[0] is Panel { Children: [.., var name] } ? name.DesiredSize.Width : Children[0].DesiredSize.Width;

    private void ArrangeUnder(double width)
    {
        var (title, computer, tools, buttons) = (Children[0], Children[1], Children[2], Children[3]);
        var side = MoreWidth + (Taken(tools) > 0 ? Taken(tools) + Gap : 0);
        title.Arrange(Centred(Math.Min(title.DesiredSize.Width, Math.Max(0, width - side)), 0, Math.Max(0, width - side), width));
        tools.Arrange(new Rect(Math.Max(0, width - MoreWidth - tools.DesiredSize.Width), 0, tools.DesiredSize.Width, _row));

        var (chip, set) = (computer.DesiredSize, buttons.DesiredSize);
        var height = _stacked ? set.Height : Math.Max(chip.Height, set.Height);
        buttons.Arrange(new Rect(Math.Max(Side, width - Side - set.Width), _row, set.Width, height));
        computer.Arrange(new Rect(Side, _stacked ? _row + height + Gap : _row, Math.Min(chip.Width, Math.Max(0, width - (2 * Side))), _stacked ? chip.Height : height));
    }
}
