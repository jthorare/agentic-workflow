using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Layout;

/// <summary>
/// One row of keys. They share the width while each word fits its share. When one doesn't, the row is swiped sideways, its keys are all as wide as the
/// widest or wider, and the edge cuts one in half, which shows that there is more.
/// </summary>
internal sealed class KeyRow : ScrollViewer
{
    // why: a finger's 44, and the point between two keys
    private const double Least = 45;

    // why: wide enough to read as two groups, and the closed phone has it left over beside eight keys of 44
    private const double MostApart = 12;

    private readonly Line _line = new();

    internal KeyRow()
    {
        Content = _line;
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden;   // why: a bar would lie over the keys
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
    }

    /// <summary>Gets the keys, left to right.</summary>
    internal Controls Keys => _line.Children;

    /// <summary>Gets or sets the key that stands a little away from the one before it, or null.</summary>
    internal Control? Apart
    {
        get => _line.Apart;
        set => _line.Apart = value;
    }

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
        private double _gap;

        internal Control? Apart { get; set; }

        internal double Room { get; set; }

        protected override Size MeasureOverride(Size availableSize)
        {
            var (widest, height) = (0d, 0d);
            foreach (var key in Children)
            {
                key.Measure(Size.Infinity);
                (widest, height) = (Math.Max(widest, key.DesiredSize.Width), Math.Max(height, key.DesiredSize.Height));
            }

            // A key needs a full 44 points after its one-point margin, even when its word would fit in less.
            var needed = Math.Max(widest, Least);
            var left = Room - (needed * Children.Count);
            _gap = Apart is null ? 0 : left < 0 ? MostApart : Math.Min(left, MostApart);   // a row that is swiped has room for all of it
            var share = (Room - _gap) / Children.Count;
            _each = needed <= share ? share : Halved(needed);
            return new Size((_each * Children.Count) + _gap, height);
        }

        // the gap counts only where it shows, which is when the last key is the one the edge cuts
        private double Halved(double needed)
        {
            var (seen, each) = Cut(Room, needed);
            return seen < Children.Count - 1 ? each : Cut(Room - _gap, needed).Each;
        }

        // how many keys show whole, and how wide each is so that the edge halves the next one
        private static (double Seen, double Each) Cut(double room, double needed)
        {
            var seen = Math.Max(1, Math.Floor((room / needed) - 0.5));
            return (seen, room / (seen + 0.5));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var apart = 0d;
            for (var i = 0; i < Children.Count; i++)
            {
                apart += ReferenceEquals(Children[i], Apart) ? _gap : 0;
                var left = Math.Floor((i * _each) + apart);
                var right = Math.Floor(((i + 1) * _each) + apart);   // why: rounded up, the last key hangs off the phone
                Children[i].Arrange(new Rect(left, 0, right - left, finalSize.Height));
            }

            return finalSize;
        }
    }
}
