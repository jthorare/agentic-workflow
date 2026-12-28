using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// A sentence with its buttons beside it. When that leaves the sentence too little width, the buttons go under it, and it has the whole width:
/// no word of it is cut in two unless it is wider than that.
/// </summary>
internal sealed class BesideOrUnder : Panel
#pragma warning restore MA0182
{
    // why: under about seven ems a sentence reads as a column of single words
    private const double LeastEms = 7;
    private bool _under;
    private double _end;

    /// <summary>Gets or sets the room between the sentence and the buttons.</summary>
    public double Spacing { get; set; }

    /// <summary>Gets or sets what wrapped buttons keep free at the right, past their own margins.</summary>
    public double WrappedEnd { get; set; }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var (words, buttons) = ((TextBlock)Children[0], Children[1]);
        buttons.Measure(Size.Infinity);
        // why: buttons that do not fit in a line wrap, with the sentence or without it, and begin no further left than it does
        var most = Math.Max(0, availableSize.Width - words.Margin.Left - WrappedEnd);
        _end = 0;
        if (buttons.DesiredSize.Width > most)
        {
            _end = WrappedEnd;
            buttons.Measure(availableSize.WithWidth(most));
        }

        var side = buttons.DesiredSize.Width;
        var room = availableSize.Width - _end - side - Spacing - words.Margin.Left - words.Margin.Right;
        _under = side > 0 && words.IsVisible && !string.IsNullOrEmpty(words.Text) && room < Math.Max(LongestWord(words, words.Text), LeastEms * words.FontSize);
        words.Measure(availableSize.WithWidth(_under || side <= 0 ? availableSize.Width : Math.Max(0, availableSize.Width - _end - side - Spacing)));
        var (first, second) = (words.DesiredSize, buttons.DesiredSize);
        return _under
            ? new Size(Math.Max(first.Width, second.Width), first.Height + Spacing + second.Height)
            : new Size(Math.Min(first.Width + (side > 0 ? Spacing + side : 0), availableSize.Width), Math.Max(first.Height, second.Height));
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (words, buttons) = (Children[0], Children[1]);
        var side = buttons.DesiredSize.Width;
        var right = Math.Max(0, finalSize.Width - _end - side);
        if (_under)
        {
            words.Arrange(new Rect(0, 0, finalSize.Width, words.DesiredSize.Height));
            buttons.Arrange(new Rect(right, words.DesiredSize.Height + Spacing, Math.Min(side, finalSize.Width), buttons.DesiredSize.Height));
        }
        else
        {
            words.Arrange(new Rect(0, 0, side > 0 ? Math.Max(0, right - Spacing) : finalSize.Width, finalSize.Height));
            buttons.Arrange(new Rect(right, 0, side, finalSize.Height));
        }

        return finalSize;
    }

    private static double LongestWord(TextBlock words, string said)
    {
        var face = new Typeface(words.FontFamily, words.FontStyle, words.FontWeight);
        return said.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new FormattedText(w, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, words.FontSize, foreground: null).Width)
            .DefaultIfEmpty(0)
            .Max();
    }
}
