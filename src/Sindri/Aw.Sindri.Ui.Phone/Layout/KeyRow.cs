using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Layout;

/// <summary>
/// One row of keys. They share the width while each word fits its share. When one doesn't, the row is swiped sideways, its keys are all as wide as the
/// widest or wider, and the edge cuts one in half, which shows that there is more.
/// </summary>
internal sealed class KeyRow : ScrollViewer
{
    // why: a finger's 44, and the key's margin of 1 at each side
    private const double Least = 46;

    private readonly Line _line = new();

    internal KeyRow()
    {
        Content = _line;
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden;   // why: a bar would lie over the keys
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
    }

    /// <summary>Gets the keys, left to right.</summary>
    internal Controls Keys => _line.Children;

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        // why: inside the scroll view the line is offered any width, and it must know how much of it shows
        if (_line.Room != availableSize.Width)
        {
            _line.Room = availableSize.Width;
            _line.InvalidateMeasure();
        }

        return base.MeasureOverride(availableSize);
    }

    private sealed class Line : Panel
    {
        private double _each;

        internal double Room { get; set; }

        protected override Size MeasureOverride(Size availableSize)
        {
            var (widest, height) = (0d, 0d);
            foreach (var key in Children)
            {
                key.Measure(Size.Infinity);
                (widest, height) = (Math.Max(widest, key.DesiredSize.Width), Math.Max(height, key.DesiredSize.Height));
            }

            var share = Room / Children.Count;
            // why: a share may be under 44 (43 on the closed Wall), as in the approved picture: eight keys in one row, none to swipe to
            _each = widest <= share ? share : Room / (Math.Max(1, Math.Floor((Room / Math.Max(widest, Least)) - 0.5)) + 0.5);
            return new Size(_each * Children.Count, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            for (var i = 0; i < Children.Count; i++)
            {
                var left = Math.Floor(i * _each);
                Children[i].Arrange(new Rect(left, 0, Math.Floor((i + 1) * _each) - left, finalSize.Height));   // why: rounded up, the last key hangs off the phone
            }

            return finalSize;
        }
    }
}
