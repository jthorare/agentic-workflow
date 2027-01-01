using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.LiveWall;
using Pane = Aw.Sindri.Ui.Phone.LiveWall.WallPane;   // why: the view's own "WallPane" is its area of panes

namespace Aw.Sindri.Ui.Phone.Views;

// The one key row under the panes. It is the typed pane's own, so a key on it can reach no other terminal.
internal sealed partial class PhoneWallView
{
    private PhoneWallViewModel? _heard;

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Hear(DataContext as PhoneWallViewModel);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Hear(wall: null);   // the row can stand in one view at a time
        base.OnDetachedFromVisualTree(e);
    }

    private void Hear(PhoneWallViewModel? wall)
    {
        _heard?.PropertyChanged -= OnWall;
        _heard = wall;
        wall?.PropertyChanged += OnWall;
        Place();
        Reveal();
    }

    private void OnWall(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(PhoneWallViewModel.Typed), StringComparison.Ordinal))
        {
            Place();
        }

        if (string.Equals(e.PropertyName, nameof(PhoneWallViewModel.Pills), StringComparison.Ordinal))
        {
            Reveal();
        }
    }

    // why: done at once, not at the next layout, so that no tap finds the old pane's row
    private void Place()
    {
        var typed = _heard?.Typed;
        Say(typed);   // a session can be renamed while its row stays
        if (KeySlot.Children is [var shown] && ReferenceEquals(shown, typed?.Keys))
        {
            return;
        }

        KeySlot.Children.Clear();
        if (typed?.Keys is { } keys)
        {
            KeySlot.Children.Add(keys);
        }

        LetGo(typed);
    }

    // why: a screen reader doesn't see the violet edge
    private static void Say(Pane? typed)
    {
        if (typed?.Keys is KeyRow row)
        {
            foreach (var key in row.Keys)
            {
                AutomationProperties.SetHelpText(key, "Sends to " + typed.Name);
            }
        }
    }

    // why: a pill that VoiceOver presses takes no focus, so the keyboard would stay on the pane that was left
    private void LetGo(Pane? typed)
    {
        var focus = TopLevel.GetTopLevel(this)?.FocusManager;
        if (focus?.GetFocusedElement() is TextBox box && WallPane.IsVisualAncestorOf(box) && !ReferenceEquals(PaneOf(box), typed))
        {
            _ = focus.Focus(element: null);
        }
    }

    private void OnKeyboard(object? sender, FocusChangedEventArgs e)
    {
        if (e.Source is TextBox box && PaneOf(box) is { } pane)
        {
            _heard?.Type(pane);
        }
    }

    private static Pane? PaneOf(Visual inside) =>
        inside.GetVisualAncestors().OfType<Border>().FirstOrDefault(static b => b.Classes.Contains("pane"))?.DataContext as Pane;
}
