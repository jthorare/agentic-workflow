using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Keyboard use of the cards in a virtualized column (<see cref="BoardView"/>, continued; issues 2776 and 5997).</summary>
internal sealed partial class BoardView
{
    private void OnCardPrepared(object? sender, ContainerPreparedEventArgs e) => TabInOrder(e.Container, e.Index);

    private void OnCardIndexChanged(object? sender, ContainerIndexChangedEventArgs e) => TabInOrder(e.Container, e.NewIndex);

    // why: a container that scrolled out is used again for a later card and keeps its old place among the panel's children, which is the order Tab follows without an index
    private static void TabInOrder(Control container, int index)
    {
        KeyboardNavigation.SetTabNavigation(container, KeyboardNavigationMode.Local);
        container.TabIndex = index;
    }

    // why: the panel keeps this one container built when it scrolls out of view, so the focused card keeps the focus and Escape still reaches the board
    private void OnCardFocused(object? sender, FocusChangedEventArgs e)
    {
        if (sender is ItemsControl cards && e.Source is Visual focused
            && focused.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => cards.IndexFromContainer(c) >= 0) is { } container)
        {
            KeyboardNavigation.SetTabOnceActiveElement(cards, container);
        }
    }

    /// <summary>Gives the focus to a card on the board, scrolled into view.</summary>
    /// <param name="card">The card; one that was only a pull request is found by it once the board has stored it.</param>
    /// <returns>False when the board doesn't draw the card, because its column is collapsed or a filter hides it.</returns>
    internal bool FocusCard(BoardCardViewModel card) =>
        ScrollToCard(card) is { } target
        && target.Cards.ContainerFromIndex(target.Index)?.GetVisualDescendants().OfType<Border>().FirstOrDefault(static b => b.Focusable)?.Focus(NavigationMethod.Tab) == true;

    private void ShowNewCard(string id)
    {
        if (Hub?.Columns.SelectMany(static c => c.Cards).FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal)) is { } card)
        {
            _ = ScrollToCard(card);
        }
    }

    private (ItemsControl Cards, int Index)? ScrollToCard(BoardCardViewModel card)
    {
        if (Hub?.Columns.FirstOrDefault(c => c.Cards.Any(card.IsShownAs)) is not { } column)
        {
            return null;
        }

        UpdateLayout();   // why: the card may have joined the column a moment ago, and only a measured panel can scroll to it
        if (this.GetVisualDescendants().OfType<ItemsControl>().FirstOrDefault(c => ReferenceEquals(c.ItemsSource, column.Cards)) is not { } cards)
        {
            return null;
        }

        var index = column.Cards.IndexOf(column.Cards.First(card.IsShownAs));
        cards.ScrollIntoView(index);
        cards.UpdateLayout();
        return (cards, index);
    }

    // the card whose face holds the control, or null
    private static BoardCardViewModel? CardAt(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(static b => b.Classes.Contains("board-card"))?.DataContext as BoardCardViewModel;
}
