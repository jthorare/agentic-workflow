using Avalonia;
using Avalonia.Controls;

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

    // why: less than three buttons' height of a list or a chat is of no use
    private const double Least = 132;

    // why: what stays of the first part at the end of a page of two, so that a finger finds the way back beside the list's own scroll
    private const double Handle = 44;

    private bool _long;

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
    protected override Size MeasureOverride(Size availableSize)
    {
        var (first, rest, last) = Parts();
        var (width, page) = (availableSize.Width, PageHeight);
        last?.Measure(new Size(width, page));
        var under = last?.DesiredSize.Height ?? 0;
        var space = Math.Max(0, page - under);
        first.Measure(new Size(width, double.PositiveInfinity));
        var high = first.DesiredSize.Height;
        _long = MayScroll && rest.IsVisible && high > 0 && space - high < Least;
        if (!_long && high > space)
        {
            first.Measure(new Size(width, space));   // why: a part that scrolls itself does so within the page
        }

        var left = _long ? Math.Max(Least, last is null ? page - Handle : space) : Math.Max(0, space - first.DesiredSize.Height);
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

    private (Control First, Control Rest, Control? Last) Parts() => (Children[0], Children[1], Children.Count > 2 ? Children[2] : null);
}
