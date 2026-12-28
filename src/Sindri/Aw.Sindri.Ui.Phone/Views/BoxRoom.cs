using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>
/// Makes the box being typed in lower until what is marked "keep" around it, its Send button included, fits the page that scrolls it. The box
/// scrolls its own text, so it can give room; a button cannot.
/// </summary>
internal sealed class BoxRoom
{
    private IDisposable? _lowered;

    /// <summary>Fits the box to the room there is now, and gives the box fitted before its own height back.</summary>
    /// <param name="focused">What is typed in.</param>
    /// <param name="keep">What has to show whole around it, if anything does.</param>
    internal void Fit(Control focused, Control? keep)
    {
        Release();
        if (focused is not TextBox box || keep?.FindAncestorOfType<ScrollViewer>() is not { } page)
        {
            return;
        }

        // why: what stands beside the box's height in what is kept, which stays the same however high the box is
        var around = Math.Max(0, keep.Bounds.Height - box.Bounds.Height);

        // why: over the box's own limit, which comes back when this one is taken away
        var own = box.GetValue(Layoutable.MaxHeightProperty);
        _lowered = box.SetValue(Layoutable.MaxHeightProperty, Math.Max(box.MinHeight, Math.Min(own, page.Viewport.Height - around)), BindingPriority.Animation);
        box.UpdateLayout();
    }

    /// <summary>Gives the box its own height back.</summary>
    internal void Release()
    {
        _lowered?.Dispose();
        _lowered = null;
    }
}
