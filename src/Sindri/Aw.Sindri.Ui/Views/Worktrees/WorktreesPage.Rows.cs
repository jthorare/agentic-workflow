using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Worktrees;

/// <summary>Keyboard use of the virtualized rows (<see cref="WorktreesPage"/>, continued; issue 7118), the same way as the cards of a board column.</summary>
internal sealed partial class WorktreesPage
{
    private void OnRowPrepared(object? sender, ContainerPreparedEventArgs e) => TabInOrder(e.Container, e.Index);

    private void OnRowIndexChanged(object? sender, ContainerIndexChangedEventArgs e) => TabInOrder(e.Container, e.NewIndex);

    // why: a container that scrolled out is used again for a later row and keeps its old place among the panel's children, which is the order Tab follows without an index
    private static void TabInOrder(Control container, int index)
    {
        KeyboardNavigation.SetTabNavigation(container, KeyboardNavigationMode.Local);
        container.TabIndex = index;
    }

    // why: the panel keeps this one container built when it scrolls out of view, so the focused row keeps the focus and Esc still reaches the page
    private void OnRowFocused(object? sender, FocusChangedEventArgs e)
    {
        if (e.Source is Visual focused && focused.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => WorktreeRows.IndexFromContainer(c) >= 0) is { } container)
        {
            KeyboardNavigation.SetTabOnceActiveElement(WorktreeRows, container);
        }
    }

    // The frame of the row at an index, scrolled into view first because a row out of view has no controls; null when there is no such row.
    private Border? FrameOf(int index)
    {
        if (index < 0)
        {
            return null;
        }

        UpdateLayout();   // why: the row may have joined the list a moment ago, and only a measured panel can scroll to it
        WorktreeRows.ScrollIntoView(index);
        WorktreeRows.UpdateLayout();
        return WorktreeRows.ContainerFromIndex(index)?.GetVisualDescendants().OfType<Border>().FirstOrDefault(static b => string.Equals(b.Name, "WorktreeFrame", StringComparison.Ordinal));
    }
}
