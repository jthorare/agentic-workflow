using Aw.Sindri.Ui.ViewModels.Board;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Views.Board;

internal sealed partial class BoardCardDetailPanel
{
    private void OnMergeKeep(object? sender, RoutedEventArgs e) => Hub?.SelectedCard?.AskMerge(asked: null);

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnMergeAsk(object? sender, RoutedEventArgs e)
    {
        if (Hub is { SelectedCard: { } card } hub)
        {
            await hub.AskMerge(card, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnMergeConfirm(object? sender, RoutedEventArgs e)
    {
        if (Hub is { SelectedCard: { } card } hub)
        {
            await hub.Merge(card, CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
