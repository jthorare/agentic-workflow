using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

// The fold "Finished (N)" under the cards of a board's Done column (issue 5999).
internal sealed partial class BoardView
{
    private void OnToggleFinished(object? sender, RoutedEventArgs e) => Hub?.Finished.Toggle();

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnMoreFinished(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            await hub.Finished.MoreAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnReopenFinished(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub && sender is Control { DataContext: BoardFinishedCard card })
        {
            await hub.Finished.ReopenAsync(card, CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
