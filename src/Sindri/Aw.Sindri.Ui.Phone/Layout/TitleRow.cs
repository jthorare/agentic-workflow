using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: HomeView.axaml places it, which the analyzer cannot see
/// <summary>
/// A tab's head, its four children in reading order: the tab's name, the computer, the buttons on the name's row, and the buttons about
/// the computer. The computer stands left of the name, and the buttons about it right of it. What doesn't fit goes to a second row: those
/// buttons first, and then the computer with them. With buttons on the name's row the computer is always on the second one.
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

    // why: a cut name keeps about five letters and the dots: as a multiple of the title's letters, and never under the points
    private const double Least = 4.5;
    private const double LeastPoints = 90;

    private bool _up;
    private bool _buttonsUp;
    private bool _stacked;
    private double _row;

    /// <summary>Whether the tab that shows has buttons for the name's row, shown at the moment or not.</summary>
    public static readonly StyledProperty<bool> HasToolsProperty = AvaloniaProperty.Register<TitleRow, bool>(nameof(HasTools));

    static TitleRow()
    {
        AffectsMeasure<TitleRow>(HasToolsProperty);
    }

    /// <summary>Gets or sets a value indicating whether the tab that shows has buttons for the name's row.</summary>
    public bool HasTools
    {
        get => GetValue(HasToolsProperty);
        set => SetValue(HasToolsProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var (title, computer, tools, buttons) = (Children[0], Children[1], Children[2], Children[3]);
        var free = new Size(double.PositiveInfinity, availableSize.Height);
        title.Measure(free);
        computer.Measure(free);
        buttons.Measure(free);
        tools.Measure(availableSize);   // why: they choose their words by the row's width

        var width = availableSize.Width;
        var room = width - Side - Gap - title.DesiredSize.Width - Gap - End;
        var natural = computer.DesiredSize.Width;
        var least = Math.Max(LeastPoints, Least * TextElement.GetFontSize(title));
        _up = !HasTools && room >= Math.Min(natural, least);
        _buttonsUp = _up && Taken(buttons) > 0 && natural + Gap + buttons.DesiredSize.Width <= room;
        return new Size(width, _up ? Beside(width, room) : Under(availableSize));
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

        return finalSize;
    }

    // why: a holder with nothing in it still asks for its margin
    private static double Taken(Control control) =>
        control.DesiredSize.Width - control.Margin.Left - control.Margin.Right > 0 ? control.DesiredSize.Width : 0;

    private double Beside(double width, double room)
    {
        var (title, computer, buttons) = (Children[0], Children[1], Children[3]);
        computer.Measure(new Size(Math.Max(0, room), double.PositiveInfinity));
        _row = Math.Max(Touch, Math.Max(computer.DesiredSize.Height, title.DesiredSize.Height));
        if (_buttonsUp)
        {
            _row = Math.Max(_row, buttons.DesiredSize.Height);
        }
        else if (Taken(buttons) > 0)
        {
            buttons.Measure(new Size(Math.Max(0, width - (2 * Side)), double.PositiveInfinity));
            return _row + buttons.DesiredSize.Height + Below;
        }

        return computer.DesiredSize.Height > 0 ? _row + Air : _row;
    }

    private double Under(Size available)
    {
        var (title, computer, tools, buttons) = (Children[0], Children[1], Children[2], Children[3]);
        var side = Taken(tools) > 0 ? Taken(tools) + Gap : 0;
        title.Measure(available.WithWidth(Math.Max(0, available.Width - side)));
        _row = Math.Max(Touch, Math.Max(title.DesiredSize.Height, tools.DesiredSize.Height));

        var inner = Math.Max(0, available.Width - (2 * Side));
        _stacked = Taken(buttons) > 0 && computer.DesiredSize.Width + Gap + buttons.DesiredSize.Width > inner;
        computer.Measure(available.WithWidth(inner));
        buttons.Measure(available.WithWidth(inner));
        var (first, second) = (computer.DesiredSize.Height, buttons.DesiredSize.Height);
        var under = _stacked ? first + Gap + second : Math.Max(first, second);
        return under > 0 ? _row + under + Below : _row;
    }

    private void ArrangeBeside(double width)
    {
        var (title, computer, tools, buttons) = (Children[0], Children[1], Children[2], Children[3]);
        var (chip, name, set) = (computer.DesiredSize, title.DesiredSize, buttons.DesiredSize);
        computer.Arrange(new Rect(Side, (_row - chip.Height) / 2, chip.Width, chip.Height));
        tools.Arrange(new Rect(width, 0, 0, _row));   // why: there are none here

        var right = width - End;
        if (_buttonsUp)
        {
            right -= set.Width;
            buttons.Arrange(new Rect(right, (_row - set.Height) / 2, set.Width, set.Height));
            right -= Gap;
        }
        else
        {
            buttons.Arrange(new Rect(Math.Max(Side, width - Side - set.Width), _row, set.Width, set.Height));
        }

        // The name keeps the middle of the row, and makes way for what would lie on it.
        var left = chip.Width > 0 ? Side + chip.Width + Gap : 0;
        title.Arrange(new Rect(Math.Clamp((width - name.Width) / 2, left, Math.Max(left, right - name.Width)), 0, name.Width, _row));
    }

    private void ArrangeUnder(double width)
    {
        var (title, computer, tools, buttons) = (Children[0], Children[1], Children[2], Children[3]);
        var side = Taken(tools) > 0 ? Taken(tools) + Gap : 0;
        title.Arrange(new Rect(0, 0, Math.Max(0, width - side), _row));
        tools.Arrange(new Rect(Math.Max(0, width - tools.DesiredSize.Width), 0, tools.DesiredSize.Width, _row));

        var (chip, set) = (computer.DesiredSize, buttons.DesiredSize);
        var height = _stacked ? chip.Height : Math.Max(chip.Height, set.Height);
        computer.Arrange(new Rect(Side, _row, Math.Min(chip.Width, Math.Max(0, width - (2 * Side))), height));
        buttons.Arrange(new Rect(Math.Max(Side, width - Side - set.Width), _stacked ? _row + height + Gap : _row, set.Width, _stacked ? set.Height : height));
    }
}
