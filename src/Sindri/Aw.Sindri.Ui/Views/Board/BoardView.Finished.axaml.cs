using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

// The fold "Finished (N)" under the cards of a board's Done column (issue 5999).
internal sealed partial class BoardView
{
#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnToggleFinished(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub)
        {
            await hub.Finished.ToggleAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnMoreFinished(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub && sender is Control more && FinishedFold(more) is { } fold)
        {
            var next = hub.Finished.Rows.Count;
            await hub.Finished.MoreAsync(CancellationToken.None).ConfigureAwait(true);
            FocusFinished(fold, next);
        }
    }

    private async void OnReopenFinished(object? sender, RoutedEventArgs e)
    {
        if (Hub is { } hub && sender is Control { DataContext: BoardFinishedCard card } button && FinishedFold(button) is { } fold)
        {
            var at = hub.Finished.Rows.IndexOf(card);
            await hub.Finished.ReopenAsync(card, CancellationToken.None).ConfigureAwait(true);
            if (!hub.Finished.Rows.Contains(card))
            {
                FocusFinished(fold, at);
            }
        }
    }
#pragma warning restore MA0155

    private static Border? FinishedFold(Control within) =>
        within.GetVisualAncestors().OfType<Border>().FirstOrDefault(static b => string.Equals(b.Name, "BoardFinishedRoot", StringComparison.Ordinal));

    // why: the button that was clicked is gone; the keyboard goes on at the row that took its place, else at the fold's header
    private static void FocusFinished(Border fold, int row) => Dispatcher.UIThread.Post(
        () =>
        {
            var controls = fold.GetVisualDescendants().OfType<Button>().ToList();
            var next = controls.Where(static b => b.DataContext is BoardFinishedCard).Skip(row).FirstOrDefault() ?? controls.OfType<ToggleButton>().FirstOrDefault();
            if (!fold.IsEffectivelyVisible)
            {
                // the last finished card is back, so the fold is gone: the column's "+ Add card" is next
                next = fold.GetVisualAncestors().OfType<Border>().FirstOrDefault(static b => b.Classes.Contains("board-column"))?.GetVisualDescendants().OfType<Button>().FirstOrDefault(static b => b.Classes.Contains("board-add-card"));
            }

            _ = next?.Focus(NavigationMethod.Tab);
        },
        DispatcherPriority.Background);
}
