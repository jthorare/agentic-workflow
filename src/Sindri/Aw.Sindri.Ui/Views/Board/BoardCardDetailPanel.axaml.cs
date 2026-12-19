using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Terminal;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The right Card Detail &amp; Live Chat side rail (Clawban parity): live interactive terminal chat + waiting prompt banner, editable Status, Priority, Due, Labels, Hands-off switch, Notes, and Agent · Rex section.</summary>
internal sealed partial class BoardCardDetailPanel : UserControl
{
    public BoardCardDetailPanel()
    {
        InitializeComponent();
    }

    /// <summary>The embedded live agent chat terminal inside the side rail.</summary>
    internal EmbeddedTerminalPane ChatTerminal => DetailChatTerminal;

    private BoardHubViewModel? Hub => DataContext as BoardHubViewModel;

    private BoardCardViewModel? CurrentCard => Hub?.SelectedCard;

    private void OnClose(object? sender, RoutedEventArgs e) => Hub?.CloseDetail();

    private void OnShowChat(object? sender, RoutedEventArgs e) => Hub?.ShowDetailChatTab();

    private void OnShowDetails(object? sender, RoutedEventArgs e) => Hub?.ShowDetailPropertiesTab();

    private void OnPeek(object? sender, RoutedEventArgs e) => CurrentCard?.Peek();

    private void OnQuickActionMenu(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && CurrentCard is { IsDraggable: true } card)
        {
            BoardView.OpenQuickActionMenu(button, card);
        }
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnStatusChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { SelectedItem: string target } combo && CurrentCard is { } card && !string.Equals(card.Column, target, StringComparison.OrdinalIgnoreCase))
        {
            await card.MoveTo(target, CancellationToken.None).ConfigureAwait(true);
            if (ReferenceEquals(CurrentCard, card))
            {
                combo.SetCurrentValue(Avalonia.Controls.Primitives.SelectingItemsControl.SelectedItemProperty, card.Column);
            }
        }
    }

    private async void OnHandsOffChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle && CurrentCard is { } card)
        {
            var desired = toggle.IsChecked == true;
            if (card.IsHandsOff != desired)
            {
                await card.SetHandsOff(desired, CancellationToken.None).ConfigureAwait(true);
                if (ReferenceEquals(CurrentCard, card))
                {
                    toggle.SetCurrentValue(Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty, card.IsHandsOff);
                }
            }
        }
    }

    private async void OnOpenInRex(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            await card.OpenInRex(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnOpenLink(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            _ = await card.OpenLink(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnStart(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            await card.Start(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnQuickActionPrimary(object? sender, RoutedEventArgs e)
    {
        if (CurrentCard is { } card)
        {
            await card.RunPrimaryQuickActionAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
