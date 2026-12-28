using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Views.Board;

#pragma warning disable MA0182 // why: only BoardView.axaml makes it, and the rule doesn't read templates
/// <summary>A title and why it is named, side by side: a narrow line trims the title first, down to a stub, and only then the reason.</summary>
internal sealed class TitleThenReason : Panel
{
    private const double TitleStub = 56;

    // why: asked how wide it would like to be, a long title or question must not push the counts and the filter off a wide line
    private const double AsksAtMost = 240;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children is not [var title, var reason])
        {
            return base.MeasureOverride(availableSize);
        }

        title.Measure(Size.Infinity);
        var stub = Math.Min(title.DesiredSize.Width, TitleStub);
        reason.Measure(availableSize.WithWidth(Math.Max(availableSize.Width - stub, 0)));
        title.Measure(availableSize.WithWidth(Math.Max(availableSize.Width - reason.DesiredSize.Width, 0)));
        var wants = double.IsPositiveInfinity(availableSize.Width) ? AsksAtMost : double.PositiveInfinity;
        var width = Math.Min(title.DesiredSize.Width, wants) + Math.Min(reason.DesiredSize.Width, wants);
        return new Size(width, Math.Max(title.DesiredSize.Height, reason.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children is not [var title, var reason])
        {
            return base.ArrangeOverride(finalSize);
        }

        var width = title.DesiredSize.Width;
        title.Arrange(new Rect(0, 0, width, finalSize.Height));
        reason.Arrange(new Rect(width, 0, Math.Max(finalSize.Width - width, 0), finalSize.Height));
        return finalSize;
    }
}
#pragma warning restore MA0182
