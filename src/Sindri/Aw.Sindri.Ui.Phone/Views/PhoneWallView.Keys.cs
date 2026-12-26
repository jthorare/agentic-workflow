using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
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
    }

    private void OnWall(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(PhoneWallViewModel.Typed), StringComparison.Ordinal))
        {
            Place();
        }
    }

    // why: done at once, not at the next layout, so that no tap finds the old pane's row
    private void Place()
    {
        var keys = _heard?.Typed?.Keys;
        if (KeySlot.Children is [var shown] && ReferenceEquals(shown, keys))
        {
            return;
        }

        KeySlot.Children.Clear();
        if (keys is not null)
        {
            KeySlot.Children.Add(keys);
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
