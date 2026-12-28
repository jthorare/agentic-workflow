using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The keys for an add box the menu bar opened (<see cref="BoardView"/>, continued; issue 6105): no button was pressed, so nothing else gives it the focus.</summary>
internal sealed partial class BoardView
{
    // the box shows only after this layout pass, so the focus is asked for once it did
    private void OnAddKeysAsked(object? sender, EventArgs e) => Dispatcher.UIThread.Post(TakeAddKeys, DispatcherPriority.Background);

    // it stays asked until the box can take the focus; on a covered page, or behind a dialog or the palette, it is let go
    private void TakeAddKeys()
    {
        if (Hub is not { AddKeysFor: { } column } hub)
        {
            return;
        }

        // why: a sheet that covers the page disables it; a sheet beside the page and the Mate drawer leave the box in view
        if (!IsEffectivelyEnabled || (this.FindAncestorOfType<ShellView>()?.DataContext is ShellViewModel shell && ShellView.AnyDialogOpen(shell)))
        {
            hub.AddKeysTaken();
            return;
        }

        if (this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsEffectivelyVisible && ReferenceEquals(t.DataContext, column) && string.Equals(t.Name, "BoardAddCardBox", StringComparison.Ordinal)) is { } box
            && box.Focus())
        {
            hub.AddKeysTaken();
        }
    }
}
