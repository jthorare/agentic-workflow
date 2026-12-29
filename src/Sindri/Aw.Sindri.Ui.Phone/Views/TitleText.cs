using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// A title. It is as large as its style says, unless its longest word is then wider than the room (all of it, for a title that doesn't wrap):
/// it shrinks until that fits, but not below the screen's smaller text. There a word that still does not fit breaks, or is trimmed.
/// </summary>
internal sealed partial class TitleText : TextBlock
#pragma warning restore MA0182
{
    /// <summary>The size the style asks for.</summary>
    public static readonly AttachedProperty<double> WantedSizeProperty = AvaloniaProperty.RegisterAttached<TitleText, TextBlock, double>("WantedSize");

    /// <summary>The size the title does not shrink below: the screen's smaller text's.</summary>
    public static readonly AttachedProperty<double> LeastSizeProperty = AvaloniaProperty.RegisterAttached<TitleText, TextBlock, double>("LeastSize");

    private bool _sized;

    static TitleText()
    {
        AffectsMeasure<TitleText>(WantedSizeProperty, LeastSizeProperty);
    }

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(TextBlock);

    public static double GetWantedSize(TextBlock title) => title.GetValue(WantedSizeProperty);

    public static void SetWantedSize(TextBlock title, double value) => title.SetValue(WantedSizeProperty, value);

    public static double GetLeastSize(TextBlock title) => title.GetValue(LeastSizeProperty);

    public static void SetLeastSize(TextBlock title, double value) => title.SetValue(LeastSizeProperty, value);

    /// <summary>How wide a piece of text is on one line.</summary>
    internal static double WidthOf(string text, Typeface face, double size) =>
        new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, foreground: null).Width;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        if (GetWantedSize(this) is > 0 and var wanted)
        {
            FontSize = Fitted(wanted, availableSize.Width - Padding.Left - Padding.Right);
            _sized = true;
        }
        else if (_sized)
        {
            // why: one control shows each page's title in turn, and a size set here must not stay for the next
            _sized = false;
            ClearValue(FontSizeProperty);
        }

        return base.MeasureOverride(availableSize);
    }

    private double Fitted(double wanted, double room)
    {
        var face = new Typeface(FontFamily, FontStyle, FontWeight);
        var said = Text ?? string.Empty;
        var longest = (TextWrapping == TextWrapping.NoWrap ? [said] : Breaks.Split(said))
            .Select(word => WidthOf(word, face, wanted))
            .DefaultIfEmpty(0)
            .Max();

        // why: a point under the room, as text is measured in fractions of one
        var fitted = longest > room - 1 && room > 1 ? Math.Floor(wanted * (room - 1) / longest) : wanted;
        return Math.Max(fitted, Math.Min(GetLeastSize(this), wanted));
    }

    // where a line may break: at a space, and after a hyphen that no digit follows
    [GeneratedRegex(@"\s+|(?<=-)(?![0-9])", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Breaks { get; }
}
