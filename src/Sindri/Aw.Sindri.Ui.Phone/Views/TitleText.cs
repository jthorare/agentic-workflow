using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// A title. It is as large as its style says, unless its longest word is then wider than the room: it shrinks until that word fits, so that no
/// title breaks inside a word.
/// </summary>
internal sealed class TitleText : TextBlock
#pragma warning restore MA0182
{
    /// <summary>The size the style asks for.</summary>
    public static readonly AttachedProperty<double> WantedSizeProperty = AvaloniaProperty.RegisterAttached<TitleText, TextBlock, double>("WantedSize");

    static TitleText()
    {
        AffectsMeasure<TitleText>(WantedSizeProperty);
    }

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(TextBlock);

    public static double GetWantedSize(TextBlock title) => title.GetValue(WantedSizeProperty);

    public static void SetWantedSize(TextBlock title, double value) => title.SetValue(WantedSizeProperty, value);

    /// <summary>How wide a piece of text is on one line.</summary>
    internal static double WidthOf(string text, Typeface face, double size) =>
        new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, foreground: null).Width;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        if (GetWantedSize(this) is > 0 and var wanted)
        {
            FontSize = Fitted(wanted, availableSize.Width - Padding.Left - Padding.Right);
        }

        return base.MeasureOverride(availableSize);
    }

    private double Fitted(double wanted, double room)
    {
        var face = new Typeface(FontFamily, FontStyle, FontWeight);
        var longest = (Text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => WidthOf(word, face, wanted))
            .DefaultIfEmpty(0)
            .Max();

        // why: a point under the room, as text is measured in fractions of one
        return longest > room - 1 && room > 1 ? Math.Floor(wanted * (room - 1) / longest) : wanted;
    }
}
