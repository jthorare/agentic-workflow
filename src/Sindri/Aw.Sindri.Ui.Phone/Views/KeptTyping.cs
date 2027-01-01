using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>Opening or closing the phone can draw an item anew, in a new text box. The box typed in stays typed in.</summary>
internal static class KeptTyping
{
    /// <summary>
    /// Redraws, and gives the new box of the same item the focus, the cursor and the selection. A box that stayed, or none that had the focus, is
    /// left alone, so no keyboard comes up by itself.
    /// </summary>
    /// <param name="view">What holds the items.</param>
    /// <param name="redraw">What draws them anew.</param>
    /// <param name="reach">What makes the picked item's drawing when a long list has none for it yet.</param>
    internal static void Across(Control view, Action redraw, Action reach)
    {
        if (TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement() is not TextBox { DataContext: IListed item } box || !view.IsVisualAncestorOf(box))
        {
            redraw();
            return;
        }

        var (id, caret, from, to) = (item.Id, box.CaretIndex, box.SelectionStart, box.SelectionEnd);
        redraw();

        // why: the new box exists only after a layout. Behind what the tab posts when the old box goes: the list that was held while typing lets go
        // first, so a question answered meanwhile is gone and takes no keyboard.
        Dispatcher.UIThread.Post(
            () =>
            {
                // why: a box tapped meanwhile is the one the person types in now
                if (!(box.IsAttachedToVisualTree() && box.IsEffectivelyVisible) && !IsInAnother(view, box) && Drawn(view, id, reach) is { } now && now.Focus())
                {
                    (now.CaretIndex, now.SelectionStart, now.SelectionEnd) = (caret, from, to);
                }
            },
            DispatcherPriority.Background);
    }

    private static bool IsInAnother(Control view, TextBox box) =>
        TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement() is TextBox other && other != box;

    private static TextBox? Drawn(Control view, string id, Action reach)
    {
        view.UpdateLayout();
        reach();
        return view.GetVisualDescendants().OfType<TextBox>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && b.DataContext is IListed item && string.Equals(item.Id, id, StringComparison.Ordinal));
    }
}
