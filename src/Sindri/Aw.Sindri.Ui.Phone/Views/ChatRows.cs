using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// The chat's rows, one under another, that stay quick to fold (issue 6039) and to resize the text of (issue 7117). After a change of width or of the phone's text
/// size only the rows near the reader are measured again. A row further away keeps its old layout, with an estimated height, until it comes near.
/// </summary>
internal sealed class ChatRows : Panel
{
    /// <summary>Defines <see cref="RowWidth"/>.</summary>
    public static readonly StyledProperty<double> RowWidthProperty = AvaloniaProperty.Register<ChatRows, double>(nameof(RowWidth), double.PositiveInfinity);

    // the sizes that a row's words use
    private const string BodySize = "Phone.Size.Body";
    private const string TextSize = "Phone.Size.Text";
    private const string CaptionSize = "Phone.Size.Caption";

    private static readonly AttachedProperty<Look> _measuredFor = AvaloniaProperty.RegisterAttached<ChatRows, Control, Look>("MeasuredFor");
    private static readonly StyledProperty<double> _body = AvaloniaProperty.Register<ChatRows, double>("BodySize");
    private static readonly StyledProperty<double> _text = AvaloniaProperty.Register<ChatRows, double>("TextSize");
    private static readonly StyledProperty<double> _caption = AvaloniaProperty.Register<ChatRows, double>("CaptionSize");

    private Look _now;

    static ChatRows()
    {
        AffectsMeasure<ChatRows>(RowWidthProperty, _body, _text, _caption);
    }

    /// <summary>Initializes a new instance of the <see cref="ChatRows"/> class.</summary>
    public ChatRows()
    {
        _ = Bind(_body, this.GetResourceObservable(BodySize));
        _ = Bind(_text, this.GetResourceObservable(TextSize));
        _ = Bind(_caption, this.GetResourceObservable(CaptionSize));
    }

    /// <summary>Gets or sets how wide a message is at most. It is set here, not by a style: a style would lay out every message again at once.</summary>
    public double RowWidth
    {
        get => GetValue(RowWidthProperty);
        set => SetValue(RowWidthProperty, value);
    }

    /// <summary>Gets a value indicating whether a row near the reader still has the layout of another width or text size.</summary>
    internal bool HasLate => Near().Any(IsLate);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        _now = new Look(availableSize.Width, Math.Min(availableSize.Width, RowWidth), GetValue(_body), GetValue(_text), GetValue(_caption));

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

    private double PlaceHeight(Control row)
    {
        if (!IsLate(row) || _now.Message <= 0)
        {
            return row.DesiredSize.Height;
        }

        // why: bigger text takes taller lines, and more of them in a long message only; a short one and the space around the words grow less. So between the
        // size's ratio and its square
        var was = row.GetValue(_measuredFor);
        var grown = was.Body > 0 ? _now.Body / was.Body : 1;
        return Math.Round(row.DesiredSize.Height * grown * Math.Sqrt(grown) * was.Message / _now.Message, MidpointRounding.ToEven);
    }

    // The sizes go on the row, over the app's: a change of the app's then reaches no words until this row is measured again.
    private void Resize(Control row)
    {
        var was = row.GetValue(_measuredFor);
        if (_now.Body <= 0 || (was.Body, was.Text, was.Caption) == (_now.Body, _now.Text, _now.Caption))
        {
            return;
        }

        row.Resources[BodySize] = _now.Body;
        row.Resources[TextSize] = _now.Text;
        row.Resources[CaptionSize] = _now.Caption;
        _ = row.SetValue(TextElement.FontSizeProperty, _now.Body);   // why: or the window's size would still be handed down to the row

        // why: a text that changes marks only itself, and a row that still counts as measured would not ask it
        foreach (var part in row.GetVisualDescendants().OfType<Layoutable>())
        {
            part.InvalidateMeasure();
        }

        row.InvalidateMeasure();
    }

    private void Measure(Control row)
    {
        Resize(row);
        row.ApplyTemplate();
        if (row is ContentPresenter { Child: StackPanel message } && message.Classes.Contains("message"))
        {
            message.MaxWidth = _now.Message;
        }

        row.Measure(new Size(_now.Room, double.PositiveInfinity));
        _ = row.SetValue(_measuredFor, _now);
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

    // The room's width, a message's widest and the text sizes, as a row was last measured for.
    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Look(double Room, double Message, double Body, double Text, double Caption);
}
