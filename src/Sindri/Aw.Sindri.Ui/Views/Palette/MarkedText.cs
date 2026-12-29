using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Aw.Sindri.Ui.Views.Palette;

/// <summary>A line of text with one run in bold. Its owner names it with the whole text, so a screen reader hears no pieces.</summary>
internal sealed class MarkedText : TextBlock
{
    public static readonly StyledProperty<string> FullProperty = AvaloniaProperty.Register<MarkedText, string>(nameof(Full), string.Empty);

    public static readonly StyledProperty<int> StartProperty = AvaloniaProperty.Register<MarkedText, int>(nameof(Start));

    public static readonly StyledProperty<int> LengthProperty = AvaloniaProperty.Register<MarkedText, int>(nameof(Length));

    public string Full
    {
        get => GetValue(FullProperty);
        set => SetValue(FullProperty, value);
    }

    public int Start
    {
        get => GetValue(StartProperty);
        set => SetValue(StartProperty, value);
    }

    public int Length
    {
        get => GetValue(LengthProperty);
        set => SetValue(LengthProperty, value);
    }

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(TextBlock);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FullProperty || change.Property == StartProperty || change.Property == LengthProperty)
        {
            Draw();
        }
    }

    // the three values arrive one at a time, so a range that does not fit yet is drawn plain
    private void Draw()
    {
        var text = Full ?? string.Empty;
        var fits = Start >= 0 && Length > 0 && Start + Length <= text.Length;
        var (start, length) = fits ? (Start, Length) : (0, 0);
        Inlines ??= [];
        Inlines.Clear();
        Inlines.Add(new Run(text[..start]));
        Inlines.Add(new Run(text.Substring(start, length)) { FontWeight = FontWeight.Bold });
        Inlines.Add(new Run(text[(start + length)..]));
    }
}
