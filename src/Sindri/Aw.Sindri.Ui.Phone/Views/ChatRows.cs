using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// The chat's rows, one under another, that stay quick to fold (issue 6039) and to read at another text size (issue 7117). After a change of width or of text size
/// only the rows near the reader are measured again. A row further away keeps its old layout, with its height guessed for the new shape, until it comes near.
/// </summary>
internal sealed class ChatRows : Panel
{
    /// <summary>Defines <see cref="RowWidth"/>.</summary>
    public static readonly StyledProperty<double> RowWidthProperty = AvaloniaProperty.Register<ChatRows, double>(nameof(RowWidth), double.PositiveInfinity);

    /// <summary>Defines <see cref="BodySize"/>.</summary>
    public static readonly StyledProperty<double> BodySizeProperty = AvaloniaProperty.Register<ChatRows, double>(nameof(BodySize));

    /// <summary>Defines <see cref="TextSize"/>.</summary>
    public static readonly StyledProperty<double> TextSizeProperty = AvaloniaProperty.Register<ChatRows, double>(nameof(TextSize));

    /// <summary>Defines <see cref="CaptionSize"/>.</summary>
    public static readonly StyledProperty<double> CaptionSizeProperty = AvaloniaProperty.Register<ChatRows, double>(nameof(CaptionSize));

    private static readonly AttachedProperty<Shape> _measuredFor = AvaloniaProperty.RegisterAttached<ChatRows, Control, Shape>("MeasuredFor");

    private Shape _now;

    static ChatRows()
    {
        AffectsMeasure<ChatRows>(RowWidthProperty, BodySizeProperty, TextSizeProperty, CaptionSizeProperty);
    }

    /// <summary>Gets or sets how wide a message is at most. It is set here, not by a style: a style would lay out every message again at once.</summary>
    public double RowWidth
    {
        get => GetValue(RowWidthProperty);
        set => SetValue(RowWidthProperty, value);
    }

    /// <summary>Gets or sets the size of a message's words. A row gets the sizes when it is measured: from the app they would lay out every message again at once.</summary>
    public double BodySize
    {
        get => GetValue(BodySizeProperty);
        set => SetValue(BodySizeProperty, value);
    }

    /// <summary>Gets or sets the size of the words of a message's buttons.</summary>
    public double TextSize
    {
        get => GetValue(TextSizeProperty);
        set => SetValue(TextSizeProperty, value);
    }

    /// <summary>Gets or sets the size of the small words around a message.</summary>
    public double CaptionSize
    {
        get => GetValue(CaptionSizeProperty);
        set => SetValue(CaptionSizeProperty, value);
    }

    /// <summary>Gets a value indicating whether a row near the reader still has the layout of another width or text size.</summary>
    internal bool HasLate => Near().Any(IsLate);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        _now = new Shape(availableSize.Width, Math.Min(availableSize.Width, RowWidth), new Sizes(BodySize, TextSize, CaptionSize));

        // why: in this order, because how far "near" reaches depends on the new heights
        foreach (var row in Near())
        {
            Measure(row);
        }

        var height = 0.0;
        foreach (var row in Children)
        {
            if (!IsLate(row))
            {
                Measure(row);   // why: it costs nothing when nothing changed
            }

            row.ClipToBounds = IsLate(row);   // why: its old layout may be taller than its place
            height += PlaceHeight(row);
        }

        return new Size(availableSize.Width, height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = 0.0;
        foreach (var row in Children)
        {
            // why: at its old width, or its texts would be laid out again
            var width = IsLate(row) ? row.GetValue(_measuredFor).Room : finalSize.Width;
            var height = PlaceHeight(row);
            row.Arrange(new Rect(0, y, width, height));
            y += height;
        }

        return finalSize;
    }

    private bool IsLate(Control row) => row.GetValue(_measuredFor) is var was && was != default && was != _now;

    // why: an estimate, good enough for the scroll bar: wider rows are lower. Larger words take taller lines, and more of them in a long message only; a short one and
    // the space around the words grow less. So between the size's ratio and its square
    private double PlaceHeight(Control row)
    {
        if (!IsLate(row) || _now.Message <= 0)
        {
            return row.DesiredSize.Height;
        }

        var was = row.GetValue(_measuredFor);
        var grown = was.Sizes.Body > 0 ? Math.Pow(_now.Sizes.Body / was.Sizes.Body, 1.5) : 1;
        return Math.Round(row.DesiredSize.Height * grown * was.Message / _now.Message, MidpointRounding.ToEven);
    }

    private void Measure(Control row)
    {
        var was = row.GetValue(_measuredFor);
        if (was.Sizes != _now.Sizes)
        {
            Pin(row, _now.Sizes, again: was != default);
        }

        row.ApplyTemplate();
        if (row is ContentPresenter { Child: StackPanel message } && message.Classes.Contains("message"))
        {
            message.MaxWidth = _now.Message;
        }

        row.Measure(new Size(_now.Room, double.PositiveInfinity));
        _ = row.SetValue(_measuredFor, _now);
    }

    // The row's own sizes stand before the app's, so a change of the app's reaches no row until the row is measured here.
    private static void Pin(Control row, Sizes sizes, bool again)
    {
        if (sizes.Body <= 0)
        {
            return;
        }

        row.Resources = new ResourceDictionary
        {
            ["Phone.Size.Body"] = sizes.Body,
            ["Phone.Size.Text"] = sizes.Text,
            ["Phone.Size.Caption"] = sizes.Caption,
        };
        _ = row.SetValue(TextElement.FontSizeProperty, sizes.Body);   // why: or the window's size would still be handed down to the row
        if (again)
        {
            // why: Measure alone would leave the old height, and how far "near" reaches depends on the new one
            foreach (var part in row.GetVisualDescendants().OfType<Layoutable>())
            {
                part.InvalidateMeasure();
            }

            row.InvalidateMeasure();
        }
    }

    // The row being read, or the last one, with a screen above and below. At the end two screens above.
    private IEnumerable<Control> Near()
    {
        if (Children.Count == 0)
        {
            yield break;
        }

        var screen = this.FindAncestorOfType<ScrollViewer>()?.Viewport.Height ?? 0;
        var reading = this.FindAncestorOfType<IReader>()?.ReadingRow;
        var at = reading is null ? Children.Count - 1 : Children.IndexOf(reading);
        yield return Children[at];
        foreach (var row in From(at, 1, 2 * screen).Concat(From(at, -1, (reading is null ? 2 : 1) * screen)))
        {
            yield return row;
        }
    }

    // The rows from one on, down or up, until they fill the room.
    private IEnumerable<Control> From(int at, int step, double room)
    {
        var filled = 0.0;
        for (var i = at + step; i >= 0 && i < Children.Count && filled < room; i += step)
        {
            yield return Children[i];
            filled += PlaceHeight(Children[i]);
        }
    }

    /// <summary>The view around the rows, which knows where the person reads.</summary>
    internal interface IReader
    {
        /// <summary>Gets the row that is being read; null at the end.</summary>
        public Control? ReadingRow { get; }
    }

    // The room's width, a message's widest and the sizes of its words, as a row was last measured for.
    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Shape(double Room, double Message, Sizes Sizes);

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Sizes(double Body, double Text, double Caption);
}
