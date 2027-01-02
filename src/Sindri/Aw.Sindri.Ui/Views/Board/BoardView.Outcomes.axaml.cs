using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>A click on an outcome opens its card at the proof, and closing the card gives the focus back (<see cref="BoardView"/>, continued).</summary>
internal sealed partial class BoardView
{
    private const int MenuOutcomes = 50;

    private (Control From, string Card)? _openedFrom;

    private void OnOutcome(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: BoardOutcomeItem item } from)
        {
            OpenOutcome(from, item.Card);
        }
    }

    private void OnProofBadge(object? sender, RoutedEventArgs e)
    {
        var card = sender switch
        {
            Control { DataContext: BoardCardViewModel open } => open.Id,
            Control { DataContext: BoardFinishedCard finished } => finished.Id,
            _ => null,
        };
        if (card is not null && sender is Control from)
        {
            OpenOutcome(from, card);
        }
    }

    private void OnRetryOutcomes(object? sender, RoutedEventArgs e) => _ = Hub?.LoadOutcomes(CancellationToken.None);

    private void OnAllOutcomes(object? sender, RoutedEventArgs e) => ListOutcomes(sender as Button, Hub?.VerifiedOutcomes ?? []);

    private void OnMoreOutcomes(object? sender, RoutedEventArgs e) => ListOutcomes(sender as Button, Hub?.VerifiedOutcomes.Skip(Hub.OutcomeChips.Count) ?? []);

    private void ListOutcomes(Button? from, IEnumerable<BoardOutcomeItem> outcomes)
    {
        List<BoardOutcomeItem> all = [.. outcomes];
        if (from is null || all.Count == 0)
        {
            return;
        }

        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var outcome in all.Take(MenuOutcomes))
        {
            var text = new TextBlock { Text = outcome.MenuText, MaxWidth = 420, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
            var item = new MenuItem { Header = text };
            Avalonia.Automation.AutomationProperties.SetName(item, outcome.Name);
            item.Click += (_, _) => OpenOutcome(from, outcome.Card);
            _ = menu.Items.Add(item);
        }

        if (all.Count > MenuOutcomes)
        {
            _ = menu.Items.Add(new MenuItem { Header = Labels.OutcomesLeftOut(all.Count - MenuOutcomes), IsEnabled = false });
        }

        menu.ShowAt(from);
    }

    private void OpenOutcome(Control from, string card)
    {
        if (Hub is not { } hub)
        {
            return;
        }

        _openedFrom = null;
        _ = hub.FocusOutcomeCard(card, CancellationToken.None);
        if (hub.SelectedCard is not { } open || !string.Equals(open.Id, card, StringComparison.Ordinal))
        {
            return;
        }

        _openedFrom = (from, card);

        // why posted: the panel has no layout yet, and a closing menu takes the focus back first
        Dispatcher.UIThread.Post(
            () =>
            {
                UpdateLayout();
                BoardCardDetail.FocusProof();
            },
            DispatcherPriority.Background);
    }

    // the card that an outcome opened was closed, or the person went on to another one
    private void GiveOutcomeFocusBack()
    {
        if (_openedFrom is not { } opened || string.Equals(Hub?.SelectedCard?.Id, opened.Card, StringComparison.Ordinal))
        {
            return;
        }

        _openedFrom = null;
        if (Hub?.SelectedCard is null)
        {
            // why the menu button: a narrow line or a new answer may have taken the chip away, and the keyboard must stand somewhere
            Dispatcher.UIThread.Post(
                () => _ = (opened.From.IsEffectivelyVisible ? opened.From : BoardMenuButton).Focus(NavigationMethod.Tab),
                DispatcherPriority.Background);
        }
    }
}
