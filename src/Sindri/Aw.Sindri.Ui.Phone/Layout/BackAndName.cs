using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// "Back" and the name after it, its two children. Where the row also has a page's buttons (class "beside") and leaves the name no room,
/// "Back" shows its arrow and keeps its accessible name.
/// </summary>
internal sealed class BackAndName : Panel
#pragma warning restore MA0182
{
    private const double Gap = 8;

    // why: about eight letters and the dots, as a multiple of the letters' size
    private const double LeastName = 5.5;

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        InvalidateArrange();   // why: Avalonia keeps the old arrange when a new height alone measures this again and the row's own place stays
        var (back, name) = ((Button)Children[0], (TextBlock)Children[1]);
        // why: the face asks for the word's room whichever it shows, so this width is the word's and the choice cannot feed itself
        back.Measure(availableSize);
        var face = (BackFace)back.Content!;   // why: the screen's axaml puts the face in the button
        face.Short = Classes.Contains("beside") && availableSize.Width - back.DesiredSize.Width - Gap < LeastName * name.FontSize;
        if (face.Short)
        {
            var around = back.Padding.Left + back.Padding.Right + back.BorderThickness.Left + back.BorderThickness.Right;
            back.Measure(availableSize.WithWidth(Math.Max(back.MinWidth, face.ArrowWidth + around)));
        }

        name.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - back.DesiredSize.Width - Gap)));
        return new Size(back.DesiredSize.Width + Gap + name.DesiredSize.Width, Math.Max(back.DesiredSize.Height, name.DesiredSize.Height));
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        var side = Children[0].DesiredSize.Width;
        Children[0].Arrange(new Rect(0, 0, side, finalSize.Height));
        Children[1].Arrange(new Rect(side + Gap, 0, Math.Max(0, finalSize.Width - side - Gap), finalSize.Height));
        return finalSize;
    }
}
