using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The board's top line (<see cref="BoardView"/>, continued; issue 6076).</summary>
internal sealed partial class BoardView
{
    private BoardCardViewModel? _pressed;

    // why: the line may name another card while the button is held; the press acts on the card it began on
    private void WireTopLine()
    {
        BoardUrgentButton.AddHandler(PointerPressedEvent, (_, _) => _pressed = Hub?.FirstWaiting, RoutingStrategies.Tunnel);
        BoardUrgentButton.AddHandler(
            KeyDownEvent,
            (_, e) =>
            {
                if (e.Key is Key.Enter or Key.Space)
                {
                    _pressed = Hub?.FirstWaiting;
                }
            },
            RoutingStrategies.Tunnel);
    }

    private void OnUrgent(object? sender, RoutedEventArgs e)
    {
        Hub?.OpenWaiting(_pressed ?? Hub.FirstWaiting);
        _pressed = null;
    }

    private void OnMore(object? sender, RoutedEventArgs e) => Hub?.ShowNextWaiting();

    private void OnConnect(object? sender, RoutedEventArgs e) => _ = Hub?.PressConnect(CancellationToken.None);

    // A toggle flips itself on a click; the filter shown is the view model's.
    private void OnRadar(object? sender, RoutedEventArgs e)
    {
        if (Hub is not { } board)
        {
            return;
        }

        board.ToggleRadar();
        if (sender is ToggleButton pill)
        {
            pill.SetCurrentValue(ToggleButton.IsCheckedProperty, board.IsRadarOn);
        }
        else if (sender is MenuItem item)
        {
            item.SetCurrentValue(MenuItem.IsCheckedProperty, board.IsRadarOn);
        }
    }
}
