using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The board's top line (<see cref="BoardView"/>, continued; issue 6076).</summary>
internal sealed partial class BoardView
{
    private const double CompactStrip = 700;
    private const double TightStrip = 500;

    private BoardCardViewModel? _pressed;

    // why: the line may name another card while the button is held; the press acts on the card it began on
    private void WireTopLine()
    {
        BoardStrip.SizeChanged += (_, e) => FitTopLine(e.NewSize.Width);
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

        // why: a press dragged off or left by the keyboard sends no Click; both of these come after the Click of a press that does
        BoardUrgentButton.PointerCaptureLost += (_, _) => _pressed = null;
        BoardUrgentButton.LostFocus += (_, _) => _pressed = null;
    }

    // why: an open card panel leaves the line a few hundred pixels; the facts give way first, then the name (the picker says it) and the filter
    private void FitTopLine(double width)
    {
        var compact = width < CompactStrip;
        var tight = width < TightStrip;
        BoardFacts.IsVisible = !compact;
        BoardName.IsVisible = !tight;
        BoardName.MaxWidth = compact ? 120 : 200;
        BoardFilterBox.Classes.Set("compact", compact);
        BoardFilterBox.IsVisible = !tight || !string.IsNullOrEmpty(BoardFilterBox.Text); // a typed filter stays in sight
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
