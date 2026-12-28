using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A box's Cut/Copy/Paste bubble: what a box keeps as its focus goes, the tap that closes it, and a fold of the phone.</summary>
internal sealed partial class PhoneView
{
    private TextBox? _held;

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

    // why: the bubble is placed once, at its word, and a fold or an unfold moves the word
    private void CloseBubble()
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox { ContextFlyout: { IsOpen: true } bubble })
        {
            bubble.Hide();
        }
    }

    private void OnHeld(object? sender, HoldingRoutedEventArgs e)
    {
        if (e.HoldingState == HoldingState.Started)
        {
            _held = (e.Source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true);
        }
    }

    // why: a finger that scrolls never lifts on the box it was held on, so that box never takes the focus and nothing would take its
    // selection, handles and bubble away. A list elsewhere that still coasts raises the same event, so only a scroll of the box counts: one
    // of what holds it, or of what is in it.
    private void OnScrolled(object? sender, ScrollGestureEventArgs e)
    {
        if (_held is not { } box || e.Source is not Visual scrolled
            || !(box.GetSelfAndVisualAncestors().Contains(scrolled) || scrolled.GetSelfAndVisualAncestors().Contains(box)))
        {
            return;
        }

        if (!box.IsFocused)
        {
            if (box.ContextFlyout is { } bubble && bubble.Target == box)
            {
                bubble.Hide();
            }

            // why: the box's own way to clear all of it. It has no public call for its handles.
            box.RaiseEvent(new FocusChangedEventArgs(LostFocusEvent));
        }

        _held = null;
    }
}
