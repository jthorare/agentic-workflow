using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// A text box and its button, side by side. When the box's hint would not fit on one line beside the button, as at the largest text, the button
/// goes under the box, which then has the whole width.
/// </summary>
internal sealed class BoxRow : Panel
#pragma warning restore MA0182
{
    private const double Gap = 8;

    // room for the caret, and for the box's own rounding
    private const double Slack = 4;

    /// <summary>The button has gone under the box, or back beside it, as after a new text size.</summary>
    internal static readonly RoutedEvent<RoutedEventArgs> UnderChangedEvent =
        RoutedEvent.Register<BoxRow, RoutedEventArgs>("UnderChanged", RoutingStrategies.Bubble);

    /// <summary>Gets a value indicating whether the button stands under the box.</summary>
    internal bool IsUnder { get; private set; }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        InvalidateArrange();   // why: Avalonia keeps the old arrange when a new height alone measures this again and the row's own place stays
        var (box, button) = ((TextBox)Children[0], Children[1]);
        button.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        var side = button.DesiredSize;
        var beside = Math.Max(0, availableSize.Width - side.Width - Gap);
        var under = beside < HintWidth(box);
        if (under != IsUnder)
        {
            IsUnder = under;
            // why: what listens changes the layout, which a measure must not
            Dispatcher.UIThread.Post(() => RaiseEvent(new RoutedEventArgs(UnderChangedEvent)));
        }

        box.Measure(IsUnder ? new Size(availableSize.Width, Math.Max(0, availableSize.Height - side.Height - Gap)) : new Size(beside, availableSize.Height));
        return new Size(availableSize.Width, IsUnder ? box.DesiredSize.Height + Gap + side.Height : Math.Max(box.DesiredSize.Height, side.Height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (box, button) = (Children[0], Children[1]);
        var side = button.DesiredSize;
        var (left, height) = (Math.Max(0, finalSize.Width - side.Width), IsUnder ? Math.Max(0, finalSize.Height - side.Height - Gap) : finalSize.Height);
        box.Arrange(new Rect(0, 0, IsUnder ? finalSize.Width : Math.Max(0, left - Gap), height));
        button.Arrange(new Rect(left, IsUnder ? height + Gap : 0, side.Width, IsUnder ? side.Height : height));
        return finalSize;
    }

    // why: the hint alone decides, so that the button does not jump while somebody types
    private static double HintWidth(TextBox box) =>
        TitleText.WidthOf(box.PlaceholderText ?? string.Empty, new Typeface(box.FontFamily, box.FontStyle, box.FontWeight), box.FontSize)
        + box.Padding.Left + box.Padding.Right + box.BorderThickness.Left + box.BorderThickness.Right + Slack;
}
