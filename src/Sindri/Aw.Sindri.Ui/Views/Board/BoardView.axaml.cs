using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Work's board: the radar pill filters, the call to action opens Connections, and a card's buttons call its view model.</summary>
internal sealed partial class BoardView : UserControl
{
    public BoardView()
    {
        InitializeComponent();
    }

    private static BoardCardViewModel? Card(object? sender) => (sender as StyledElement)?.DataContext as BoardCardViewModel;

    // A toggle flips itself on a click; the filter shown is the view model's.
    private void OnRadar(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardHubViewModel board)
        {
            return;
        }

        board.ToggleRadar();
        if (sender is ToggleButton pill)
        {
            pill.SetCurrentValue(ToggleButton.IsCheckedProperty, board.IsRadarOn);   // keeps the binding: the filter also goes off without a click
        }
    }

    private void OnConnect(object? sender, RoutedEventArgs e) => (DataContext as BoardHubViewModel)?.RequestConnect();

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnRetry(object? sender, RoutedEventArgs e)
    {
        if (DataContext is BoardHubViewModel board)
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
