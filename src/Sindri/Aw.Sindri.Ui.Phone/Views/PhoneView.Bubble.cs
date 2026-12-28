using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A box's Cut/Copy/Paste bubble: where the focus is when it opens, the tap that closes it, and a fold of the phone.</summary>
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

    // why: all boxes share one bubble. A long press opens it on a box before that box has the focus, and a box that loses its focus keeps its
    // selection and handles while the bubble is open. So the focus moves first.
    private static void OnBubbleAsked(object? sender, ContextRequestedEventArgs e)
    {
        if (!e.Handled && (e.Source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is { IsFocused: false } box)
        {
            _ = box.Focus();
        }
    }

    // why: the bubble is placed once, at its word, and a fold or an unfold moves the word
    private void CloseBubble()
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox { ContextFlyout: { IsOpen: true } bubble })
        {
            bubble.Hide();
        }
    }
}
