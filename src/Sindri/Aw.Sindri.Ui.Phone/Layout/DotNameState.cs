using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>A state's dot, a name and the state in words, in one row. A row that would leave the name too little room shows the dot alone for the state.</summary>
internal sealed class DotNameState : Panel
#pragma warning restore MA0182
{
    private const double Gap = 6;
    private const double LeastName = 80;

    public DotNameState()
    {
        ClipToBounds = true;
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var (dot, name, state) = (Children[0], Children[1], Children[2]);
        dot.Measure(Size.Infinity);
        state.Measure(Size.Infinity);
        var before = dot.DesiredSize.Width + Gap;
        var after = Room(availableSize.Width);
        name.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - before - after)));
        var height = Math.Max(dot.DesiredSize.Height, Math.Max(name.DesiredSize.Height, state.DesiredSize.Height));
        return new Size(Math.Min(before + name.DesiredSize.Width + after, availableSize.Width), height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (dot, name, state) = (Children[0], Children[1], Children[2]);
        var before = dot.DesiredSize.Width + Gap;
        var after = Room(finalSize.Width);
        var width = Math.Min(name.DesiredSize.Width, Math.Max(0, finalSize.Width - before - after));
        dot.Arrange(new Rect(0, 0, dot.DesiredSize.Width, finalSize.Height));
        name.Arrange(new Rect(before, 0, Math.Max(0, finalSize.Width - before - after), finalSize.Height));
        // why: outside the row it is clipped, and a screen reader still says it
        var at = after > 0 ? before + width + Gap : finalSize.Width + Gap;
        state.Arrange(new Rect(at, 0, state.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }

    // what the state takes on the name's right: nothing when the name would get too little beside it
    private double Room(double width)
    {
        var state = Children[2].DesiredSize.Width;
        var taken = state > 0 ? state + Gap : 0;
        return width - Children[0].DesiredSize.Width - Gap - taken >= LeastName ? taken : 0;
    }
}
