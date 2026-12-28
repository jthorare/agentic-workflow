using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// The chat's rows, one under another, that stay quick to fold (issue 6039). After a change of width only the rows near the reader are measured again. A row further
/// away keeps its old layout, with its height scaled by old width / new width, until it comes near.
/// </summary>
internal sealed class ChatRows : Panel
{
    /// <summary>Defines <see cref="RowWidth"/>.</summary>
    public static readonly StyledProperty<double> RowWidthProperty = AvaloniaProperty.Register<ChatRows, double>(nameof(RowWidth), double.PositiveInfinity);

    private static readonly AttachedProperty<Widths> _measuredFor = AvaloniaProperty.RegisterAttached<ChatRows, Control, Widths>("MeasuredFor");

    private Widths _now;

    static ChatRows()
    {
        AffectsMeasure<ChatRows>(RowWidthProperty);
    }

    /// <summary>Gets or sets how wide a message is at most. It is set here, not by a style: a style would lay out every message again at once.</summary>
    public double RowWidth
    {
        get => GetValue(RowWidthProperty);
        set => SetValue(RowWidthProperty, value);
    }

    /// <summary>Gets a value indicating whether a row near the reader still has the layout of another width.</summary>
    internal bool HasLate => Near().Any(IsLate);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        _now = new Widths(availableSize.Width, Math.Min(availableSize.Width, RowWidth));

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

    private double PlaceHeight(Control row) => IsLate(row) && _now.Message > 0
        ? Math.Round(row.DesiredSize.Height * row.GetValue(_measuredFor).Message / _now.Message, MidpointRounding.ToEven)
        : row.DesiredSize.Height;

    private void Measure(Control row)
    {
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

    // The room's width and a message's widest, as a row was last measured for.
    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Widths(double Room, double Message);
}
