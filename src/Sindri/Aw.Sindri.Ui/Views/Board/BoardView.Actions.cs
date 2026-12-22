using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The board's handlers that wait on the app (<see cref="BoardView"/>, continued).</summary>
internal sealed partial class BoardView
{
#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnToggleSettings(object? sender, RoutedEventArgs e)
    {
        if (Hub is not { } hub)
        {
            return;
        }

        await hub.ToggleSettingsAsync(CancellationToken.None).ConfigureAwait(true);
        if (sender is ToggleButton toggle)
        {
            toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, hub.IsSettingsOpen);
        }
    }

    private async void OnSidebarBoard(object? sender, RoutedEventArgs e)
    {
        if (sender is StyledElement { DataContext: BoardChoice choice } && Hub is { } hub)
        {
            await hub.Pick(choice.Id, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnSubmitAddBoard(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            await hub.SubmitAddBoard(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void OnToggleRemoved(object? sender, RoutedEventArgs e) => Hub?.ToggleRemovedCards();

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

    private async void OnSyncLinear(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            await hub.SyncLinear(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnMakeRexWall(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            _ = await hub.MakeRexWallAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRestoreRexWall(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            _ = await hub.RestoreRexWallAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnNewBoardKey(object? sender, KeyEventArgs e)
    {
        if (Hub is not { } hub)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await hub.SubmitAddBoard(CancellationToken.None).ConfigureAwait(true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            hub.CancelAddBoard();
        }
    }

    private async void OnQuickAddKeyDown(object? sender, KeyEventArgs e)
    {
        if (Column(sender) is not { } col || Hub is not { } hub)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await hub.SubmitAddCard(col, CancellationToken.None).ConfigureAwait(true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            col.CancelAddCard();
        }
    }

    private async void OnRetry(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } board)
        {
            await board.Retry(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnOpenInRex(object? sender, RoutedEventArgs e)
    {
        if (Card(sender) is { } card)
        {
            await card.OpenInRex(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnOpenLink(object? sender, RoutedEventArgs e)
    {
        if (Card(sender) is { } card)
        {
            _ = await card.OpenLink(CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
