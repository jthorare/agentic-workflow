using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// A page in a <see cref="PageScroll"/>: a note or a question, then the list or the chat, then what may follow them, as the message box. The list
/// takes what the others leave, so the page doesn't scroll. When that is too little, the note is shown whole, at the top, and the page scrolls.
/// </summary>
internal sealed class FirstThenRest : Panel
#pragma warning restore MA0182
{
    public static readonly StyledProperty<bool> MayScrollProperty = AvaloniaProperty.Register<FirstThenRest, bool>(nameof(MayScroll), defaultValue: true);

    public static readonly StyledProperty<object?> LeadsProperty = AvaloniaProperty.Register<FirstThenRest, object?>(nameof(Leads));

    // why: less than three buttons' height of a list or a chat is of no use
    private const double Least = 132;

    // why: what stays of the first part at the end of a page of two, so that a finger finds the way back beside the list's own scroll
    private const double Handle = 44;

    private bool _long;

    // why: whether the page was scrolled down when typing or a resize stopped it being long, so that it goes there again
    private bool _wasDown;

    static FirstThenRest()
    {
        AffectsMeasure<FirstThenRest>(MayScrollProperty);
    }

    /// <summary>Gets or sets a value indicating whether the page may get longer than the screen.</summary>
    public bool MayScroll
    {
        get => GetValue(MayScrollProperty);
        set => SetValue(MayScrollProperty, value);
    }

    /// <summary>Gets or sets what the first part asks or says now. A new one starts at the top of the page.</summary>
    public object? Leads
    {
        get => GetValue(LeadsProperty);
        set => SetValue(LeadsProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether the first part stands under the second while both fit.</summary>
    public bool FirstBelow { get; set; }

    /// <summary>Gets or sets the height of the screen's part that shows the page; <see cref="PageScroll"/> sets it.</summary>
    internal double PageHeight
    {
        get;
        set
        {
            if (!field.Equals(value))
            {
                field = value;
                InvalidateMeasure();
            }
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LeadsProperty && Parent is ScrollViewer page)
        {
            // why: a page keeps an offset it can't show, and would open the next question or note there
            (_wasDown, page.Offset) = (false, default);
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var (first, rest, last) = Parts();
        var (width, page) = (availableSize.Width, PageHeight);
        var under = Under(last, new Size(width, page));
        var space = Math.Max(0, page - under);
        var wasLong = _long;
        var high = Lead(first, rest.IsVisible, new Size(width, space));
        Keep(wasLong, high);
        var left = _long ? TallRest(last is not { IsVisible: true }, page, space) : Math.Max(0, space - high);
        rest.Measure(new Size(width, left));
        return new Size(width, _long ? high + left + under : page);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (first, rest, last) = Parts();
        var under = Math.Min(last?.DesiredSize.Height ?? 0, finalSize.Height);
        var space = finalSize.Height - under;
        var high = Math.Min(first.DesiredSize.Height, space);
        var left = space - high;
        last?.Arrange(new Rect(0, space, finalSize.Width, under));
        if (!rest.IsVisible)
        {
            first.Arrange(new Rect(finalSize));
        }
        else if (FirstBelow && !_long)
        {
            rest.Arrange(new Rect(0, 0, finalSize.Width, left));
            first.Arrange(new Rect(0, left, finalSize.Width, high));
        }
        else
        {
            first.Arrange(new Rect(0, 0, finalSize.Width, high));
            rest.Arrange(new Rect(0, high, finalSize.Width, left));
        }

        return finalSize;
    }

    private static double Under(Control? last, Size page)
    {
        last?.Measure(page);
        return last?.DesiredSize.Height ?? 0;
    }

    // why: a page of two keeps a handle of its first part in sight; with a third part, that one is what a finger finds
    private static double TallRest(bool two, double page, double space) => Math.Max(Least, two ? page - Handle : space);

    private static void ToEnd(ScrollViewer? page)
    {
        if (page is null)
        {
            return;
        }

        // why: a real number: an offset of infinity is kept, and applied when the page grows later
        page.Offset = new Vector(0, Math.Max(0, page.Extent.Height - page.Viewport.Height));
    }

    // why: a box that is typed in, or the opened phone, takes the scrolling away for a while, and the person was at the box or the list
    private void Keep(bool wasLong, double high)
    {
        if (high <= 0)
        {
            _wasDown = false;
        }
        else if (wasLong && !_long)
        {
            _wasDown = Parent is ScrollViewer { Offset.Y: > 0.5 };
        }
        else if (!wasLong && _long && _wasDown)
        {
            _wasDown = false;
            Dispatcher.UIThread.Post(() => ToEnd(Parent as ScrollViewer), DispatcherPriority.Background);
        }
        else if (!wasLong && _long && Parent is ScrollViewer page)
        {
            // why: a short page asked to show a card keeps an offset it can't show, and would open there once it is long
            page.Offset = default;
        }
    }

    // the first part's height, and whether it leads a page that scrolls
    private double Lead(Control first, bool more, Size space)
    {
        first.Measure(space.WithHeight(double.PositiveInfinity));
        var high = first.DesiredSize.Height;
        _long = MayScroll && more && high > 0 && space.Height - high < Least;
        if (!_long && high > space.Height)
        {
            first.Measure(space);   // why: a part that scrolls itself does so within the page
        }

        return first.DesiredSize.Height;
    }

    private (Control, Control, Control?) Parts() => (Children[0], Children[1], Children.Count > 2 ? Children[2] : null);
}
