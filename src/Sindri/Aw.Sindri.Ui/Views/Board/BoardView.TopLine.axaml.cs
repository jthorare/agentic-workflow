using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The board's top line (<see cref="BoardView"/>, continued; issue 6076).</summary>
internal sealed partial class BoardView
{
    private const double TightStrip = 500;

    private static readonly string?[] _lineWords =
    [
        nameof(BoardHubViewModel.UrgentName), nameof(BoardHubViewModel.MoreText), nameof(BoardHubViewModel.FactsText), nameof(BoardHubViewModel.BoardName),
        nameof(BoardHubViewModel.ShowsCompactPicker),
    ];

    private BoardCardViewModel? _pressed;
    private bool _enterHeld;

    // why: the line may name another card while the button is held; the press acts on the card it began on
    private void WireTopLine()
    {
        BoardStrip.SizeChanged += (_, _) => FitTopLine();
        IgnoreRepeatsOfTheEnterThatPressed();
        BoardUrgentButton.AddHandler(PointerPressedEvent, (_, _) => _pressed = Hub?.FirstWaiting, RoutingStrategies.Tunnel);
        BoardUrgentButton.AddHandler(
            KeyDownEvent,
            (_, e) =>
            {
                if (e.Key is Key.Enter or Key.Space)
                {
                    _pressed = Hub?.FirstWaiting;
                    _enterHeld |= e.Key == Key.Enter;
                }
            },
            RoutingStrategies.Tunnel);

        // why: a press dragged off or left by the keyboard sends no Click; both of these come after the Click of a press that does
        BoardUrgentButton.PointerCaptureLost += (_, _) => _pressed = null;
        BoardUrgentButton.LostFocus += (_, _) => _pressed = null;
    }

    // why: "Answer" moves the focus to a choice on key down, and the repeats of a held Enter would press it
    private void IgnoreRepeatsOfTheEnterThatPressed()
    {
        AddHandler(KeyDownEvent, (_, e) => e.Handled |= _enterHeld && e.Key == Key.Enter, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => _enterHeld &= e.Key != Key.Enter, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    // why: what is said elsewhere gives way before the line cuts why a card waits: the counts and the name the picker shows, then the filter
    private void FitTopLine()
    {
        var room = BoardStrip.Bounds.Width - BoardStrip.Padding.Left - BoardStrip.Padding.Right - BoardStrip.BorderThickness.Left - BoardStrip.BorderThickness.Right;
        if (room <= 0)
        {
            return;
        }

        Drop(facts: false, filter: false);
        var compact = !Fits(room);
        Drop(compact, filter: false);
        if (compact && !Fits(room))
        {
            Drop(facts: true, filter: true);
        }

        BoardLine.InvalidateMeasure();
    }

    private void Drop(bool facts, bool filter)
    {
        var tight = BoardStrip.Bounds.Width < TightStrip;
        BoardFacts.IsVisible = !facts;
        BoardName.IsVisible = !tight && !(facts && Hub?.ShowsCompactPicker == true);
        BoardName.MaxWidth = facts ? 120 : 200;
        BoardFilterBox.Classes.Set("compact", facts);

        // why: a typed filter, and one being typed in, stays in sight
        BoardFilterBox.IsVisible = !(filter || tight) || !string.IsNullOrEmpty(BoardFilterBox.Text) || BoardFilterBox.IsKeyboardFocusWithin;
    }

    private bool Fits(double room)
    {
        BoardLine.InvalidateMeasure();
        BoardLine.Measure(Size.Infinity);
        return BoardLine.DesiredSize.Width <= room;
    }

    // why: the words on the line change without the strip changing its size; the bindings have them only after this event
    private void RefitTopLine(string? changed)
    {
        if (_lineWords.Contains(changed, StringComparer.Ordinal))
        {
            Dispatcher.UIThread.Post(FitTopLine, DispatcherPriority.Loaded);
        }
    }

    private void OnUrgent(object? sender, RoutedEventArgs e)
    {
        var card = _pressed ?? Hub?.FirstWaiting;
        _pressed = null;
        if (card is null || !AnswerOnCard(card))
        {
            Hub?.OpenWaiting(card);
        }
    }

    // why: a card that shows its question's choices is answered there, and the panel would push it off the screen
    private bool AnswerOnCard(BoardCardViewModel card)
    {
        if (!card.HasAnswerChoices || Hub?.Columns.FirstOrDefault(c => c.Cards.Any(card.IsShownAs)) is not { } column)
        {
            return false;
        }

        column.IsCollapsed = false;
        if (!FocusCard(card) || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not Border face)
        {
            return false;
        }

        face.BringIntoView();
        UpdateLayout();
        var first = face.GetVisualDescendants().OfType<BoardCardQuestion>().SelectMany(static q => q.GetVisualDescendants().OfType<Button>())
            .FirstOrDefault(static b => b.IsEffectivelyVisible);
        return first?.Focus(NavigationMethod.Tab) == true;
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
