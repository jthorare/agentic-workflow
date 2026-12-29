using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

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
    internal const double Least = 132;

    // why: what stays of the first part at the end of a page of two, so that a finger finds the way back beside the list's own scroll
    private const double Handle = 44;

    private bool _long;

    // why: whether the page was scrolled down when typing or a resize stopped it being long, so that it goes there again
    private bool _wasDown;

    // why: the screen got another height since the last measure, as when the keyboard comes
    private bool _resized;

    private ReadingPeer? _reading;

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

    /// <summary>Gets or sets a value indicating whether a screen reader reads the first part where it stands, and not always first.</summary>
    public bool ReadsAsSeen { get; set; }

    /// <summary>Gets or sets the height of the screen's part that shows the page; <see cref="PageScroll"/> sets it.</summary>
    internal double PageHeight
    {
        get;
        set
        {
            if (!field.Equals(value))
            {
                (field, _resized) = (value, true);
                InvalidateMeasure();
            }
        }
    }

    private bool FirstStandsBelow => FirstBelow && !_long;

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => _reading = new ReadingPeer(this);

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
        if (wasLong != _long)
        {
            // why: after the layout, as the screen reader's side reads the parts as soon as it is told
            Dispatcher.UIThread.Post(() => _reading?.Reorder(), DispatcherPriority.Background);
        }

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
        else if (FirstStandsBelow)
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

    private static void Stand(ScrollViewer? page, bool atEnd, TextBox? typed)
    {
        if (page is null)
        {
            return;
        }

        // why: a real number: an offset of infinity is kept, and applied when the page grows later
        page.Offset = atEnd ? new Vector(0, Math.Max(0, page.Extent.Height - page.Viewport.Height)) : default;

        // why: the list around the box stops the request before the page hears it, so the page went to the list first
        typed?.BringIntoView();
    }

    // why: a box that is typed in, or the opened phone, takes the scrolling away for a while, and the person was at the box or the list
    private void Keep(bool wasLong, double high)
    {
        var resized = _resized;
        _resized = false;
        if (high <= 0)
        {
            _wasDown = false;
        }
        else if (wasLong && !_long)
        {
            _wasDown = Parent is ScrollViewer { Offset.Y: > 0.5 };
        }
        else if (_long)
        {
            Place(!wasLong, resized);
        }
    }

    // why: a page that became long starts at its top, but never takes the box that is typed in off the screen
    private void Place(bool became, bool resized)
    {
        var typed = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox box && this.IsVisualAncestorOf(box) ? box : null;
        if (!became && !(resized && typed is not null))
        {
            return;
        }

        // why: after the layout, so that an offset the short page was asked for, which shows only now, is replaced too
        var atEnd = _wasDown || typed is not null;
        _wasDown = false;
        Dispatcher.UIThread.Post(() => Stand(Parent as ScrollViewer, atEnd, typed), DispatcherPriority.Background);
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

    // why: VoiceOver reads in the order of the tree, and the first part may stand under the second
    private sealed class ReadingPeer(FirstThenRest owner) : NoneAutomationPeer(owner)
    {
        internal void Reorder() => InvalidateChildren();

        protected override IReadOnlyList<AutomationPeer>? GetChildrenCore()
        {
            var read = base.GetChildrenCore();
            if (read is null || !owner.ReadsAsSeen || !owner.FirstStandsBelow)
            {
                return read;
            }

            var first = ControlAutomationPeer.CreatePeerForElement(owner.Children[0]);
            var rest = ControlAutomationPeer.CreatePeerForElement(owner.Children[1]);
            if (!read.Contains(first) || !read.Contains(rest))
            {
                return read;
            }

            List<AutomationPeer> seen = [.. read.Where(peer => peer != first)];
            seen.Insert(seen.IndexOf(rest) + 1, first);
            return seen;
        }
    }
}
