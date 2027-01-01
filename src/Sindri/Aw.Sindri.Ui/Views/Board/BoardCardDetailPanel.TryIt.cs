using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Views.Board;

internal sealed partial class BoardCardDetailPanel
{
    private void OnTryIt(object? sender, RoutedEventArgs e)
    {
        if (Hub is { SelectedCard: { } card } hub)
        {
            hub.OpenTryIt?.Invoke(card);
        }
    }
}
