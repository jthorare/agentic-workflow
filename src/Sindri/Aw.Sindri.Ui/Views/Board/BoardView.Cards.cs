using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Keyboard use of a virtualized column (<see cref="BoardView"/>, continued; issues 2776 and 5997).</summary>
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
}
