using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>The room a word takes in the font of its place. It draws nothing and is no text, so a screen reader finds nothing there.</summary>
internal sealed class WordRoom : Control
#pragma warning restore MA0182
{
    /// <summary>The word to make room for.</summary>
    public static readonly StyledProperty<string> WordProperty = AvaloniaProperty.Register<WordRoom, string>(nameof(Word), "");

    static WordRoom()
    {
        AffectsMeasure<WordRoom>(WordProperty, TextElement.FontSizeProperty, TextElement.FontFamilyProperty, TextElement.FontWeightProperty);
    }

    /// <summary>Gets or sets the word.</summary>
    public string Word
    {
        get => GetValue(WordProperty);
        set => SetValue(WordProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var face = new Typeface(TextElement.GetFontFamily(this), TextElement.GetFontStyle(this), TextElement.GetFontWeight(this));
        using var drawn = new TextLayout(Word, face, TextElement.GetFontSize(this), foreground: null);
        return new Size(drawn.WidthIncludingTrailingWhitespace, drawn.Height);
    }
}
