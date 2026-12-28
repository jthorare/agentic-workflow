using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

internal sealed partial class BoardView
{
    private void OnToggleRemoved(object? sender, RoutedEventArgs e) => Hub?.ToggleRemovedCards();

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnUndoRemove(object? sender, RoutedEventArgs e)
    {
        if (Hub is { JustRemoved: { } card } hub)
        {
            await hub.RestoreCardAsync(card, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRestoreCard(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub && sender is Control { DataContext: BoardRemovedCard card })
        {
            await hub.RestoreCardAsync(card, CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
