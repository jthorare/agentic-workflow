using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The tap that closes a box's Cut/Copy/Paste bubble goes on to another box under the finger.</summary>
internal sealed partial class PhoneView
{
    // why: Avalonia's layer under an open bubble takes the press that closes it, so the first box kept the focus, and typing replaced its
    // selection. Only a box gets that press: a button such as "Send" must not act on it.
    private void OnBubblePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is TopLevel top && top.FocusManager?.GetFocusedElement() is TextBox { ContextFlyout.IsOpen: true } typed)
        {
            var box = this.GetVisualsAt(e.GetPosition(this)).FirstOrDefault()?.FindAncestorOfType<TextBox>(includeSelf: true);

            // The layer reads this after the press has tunnelled down, which is here.
            foreach (var popup in top.OpenedPopups)
            {
                popup.OverlayDismissEventPassThrough = box is not null && box != typed;
            }
        }
    }
}
