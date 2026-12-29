using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// What "Back" shows: its word, its arrow, or a cross on a page that closes. It asks for the word's room, so that which of the word and the arrow
/// shows changes no measure; the panel around it gives the button less. A cross asks for its own room only, which the page's name needs. It is drawn and is no text, so a screen reader finds only the button's name.
/// </summary>
internal sealed class BackFace : Control
#pragma warning restore MA0182
{
    /// <summary>The <see cref="Closes"/> property.</summary>
    public static readonly StyledProperty<bool> ClosesProperty = AvaloniaProperty.Register<BackFace, bool>(nameof(Closes));

    static BackFace()
    {
        AffectsRender<BackFace>(ClosesProperty);
        AffectsMeasure<BackFace>(ClosesProperty, TextElement.FontSizeProperty, TextElement.FontFamilyProperty, TextElement.FontWeightProperty);
        AffectsRender<BackFace>(TextElement.ForegroundProperty);
    }

    /// <summary>Gets or sets a value indicating whether the arrow shows.</summary>
    public bool Short
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets a value indicating whether a cross shows.</summary>
    public bool Closes
    {
        get => GetValue(ClosesProperty);
        set => SetValue(ClosesProperty, value);
    }

    /// <summary>Gets the arrow's width.</summary>
    public double ArrowWidth => Text("←").Width;

    private double CrossSide => TextElement.GetFontSize(this) * 0.8;

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        if (Closes)
        {
            DrawCross(context);
            return;
        }

        var text = Text(Short ? "←" : "Back");
        context.DrawText(text, new Point((Bounds.Width - text.Width) / 2, (Bounds.Height - text.Height) / 2));
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var word = Text("Back");
        return new Size(Closes ? CrossSide : word.Width, word.Height);
    }

    private void DrawCross(DrawingContext context)
    {
        var side = CrossSide;
        var box = new Rect((Bounds.Width - side) / 2, (Bounds.Height - side) / 2, side, side);
        var pen = new Pen(TextElement.GetForeground(this), thickness: 2, lineCap: PenLineCap.Round);
        context.DrawLine(pen, box.TopLeft, box.BottomRight);
        context.DrawLine(pen, box.TopRight, box.BottomLeft);
    }

    private FormattedText Text(string words) => new(
        words,
        CultureInfo.InvariantCulture,
        FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), TextElement.GetFontStyle(this), TextElement.GetFontWeight(this)),
        TextElement.GetFontSize(this),
        TextElement.GetForeground(this));
}
