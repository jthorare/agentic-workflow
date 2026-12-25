using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Layout;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>Scrolls a <see cref="FirstThenRest"/> page as a whole, and tells it how high the page is.</summary>
internal sealed class PageScroll : ScrollViewer
#pragma warning restore MA0182
{
    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Content is FirstThenRest page)
        {
            page.PageHeight = availableSize.Height;
        }

        return base.MeasureOverride(availableSize);
    }
}
