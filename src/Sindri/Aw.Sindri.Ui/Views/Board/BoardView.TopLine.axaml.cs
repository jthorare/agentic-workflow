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
    private const int Everything = 4;

    private static readonly string?[] _lineWords =
    [
        nameof(BoardHubViewModel.UrgentName), nameof(BoardHubViewModel.MoreText), nameof(BoardHubViewModel.FactsText), nameof(BoardHubViewModel.BoardName),
        nameof(BoardHubViewModel.ShowsCompactPicker), nameof(BoardHubViewModel.HasFilterQuery),
        nameof(BoardHubViewModel.ShowsOutcomes), nameof(BoardHubViewModel.OutcomesRatioText),
        nameof(BoardHubViewModel.IsReadingOutcomes), nameof(BoardHubViewModel.HasOutcomesError),
        nameof(BoardHubViewModel.MoreOutcomesText),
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

    // why: what is said elsewhere gives way before the line cuts why a card waits: the outcome chips, the counts and the name the picker shows, then the filter
    private void FitTopLine()
    {
        var room = BoardStrip.Bounds.Width - BoardStrip.Padding.Left - BoardStrip.Padding.Right - BoardStrip.BorderThickness.Left - BoardStrip.BorderThickness.Right;
        if (room <= 0)
        {
            return;
        }

        var given = 0;
        Drop(given);
        while (given < Everything && !Fits(room))
        {
            Drop(++given);
        }

        BoardLine.InvalidateMeasure();
    }

    // 1: the outcome chips (the ratio lists them); 2: the counts and the name the picker says; 3: the filter; 4: the ratio's word, Settings (the menu has Workflows), "n more" as "+n" and the wide gaps
    private void Drop(int given)
    {
        var tight = BoardStrip.Bounds.Width < TightStrip;
        var facts = given >= 2;
        var bare = given >= Everything;
        DropOutcomes(chips: given >= 1, words: bare || tight);
        BoardFacts.IsVisible = !facts;
        BoardName.IsVisible = !tight && !(facts && Hub?.ShowsCompactPicker == true);
        BoardName.MaxWidth = facts ? 120 : 200;
        BoardFilterBox.Classes.Set("compact", facts);

        // why: a typed filter, and one being typed in, stays in sight
        BoardFilterBox.IsVisible = !(given >= 3 || tight) || !string.IsNullOrEmpty(BoardFilterBox.Text) || BoardFilterBox.IsKeyboardFocusWithin;
        BoardSettingsButton.IsVisible = !bare;
        BoardMoreLong.IsVisible = !bare;
        BoardMoreShort.IsVisible = bare;
        BoardLine.ColumnSpacing = bare ? 4 : 12;
    }

    private void DropOutcomes(bool chips, bool words)
    {
        BoardOutcomeChips.IsVisible = !chips && Hub?.ShowsOutcomes == true;
        BoardOutcomesReading.IsVisible = !chips && Hub?.IsReadingOutcomes == true;
        (BoardOutcomesRatioLong.IsVisible, BoardOutcomesRatioShort.IsVisible) = (!words, words);
        (BoardOutcomesRetryLong.IsVisible, BoardOutcomesRetryShort.IsVisible) = (!words, words);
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

    // why: the person asked to answer this card, so what hides it goes
    private static void Reveal(BoardHubViewModel board, BoardColumnViewModel column, BoardCardViewModel card)
    {
        if (!column.Cards.Any(card.IsShownAs))
        {
            board.FilterQuery = string.Empty;
            board.SetRadar(on: false);
        }

        column.IsCollapsed = false;
    }

    // why: a card that shows its question's choices is answered there, and the panel would push it off the screen
    private bool AnswerOnCard(BoardCardViewModel card)
    {
        if (!card.HasAnswerChoices || Hub is not { } board || board.Columns.FirstOrDefault(c => c.All.Contains(card)) is not { } column)
        {
            return false;
        }

        Reveal(board, column, card);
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

    // why: a narrow line leaves the box off, so the menu puts it back; posted, because the closing menu takes the focus back first
    private void OnFilterCards(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(
        () =>
        {
            BoardFilterBox.IsVisible = true;
            _ = BoardFilterBox.Focus(NavigationMethod.Tab);
            FitTopLine();
        },
        DispatcherPriority.Background);

    private void OnClearFilter(object? sender, RoutedEventArgs e)
    {
        Hub?.ClearFilter();
        _ = BoardFilterBox.Focus();
    }

    private void OnFilterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Hub is { FilterQuery.Length: > 0 } hub)
        {
            hub.ClearFilter();
            e.Handled = true;
        }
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
