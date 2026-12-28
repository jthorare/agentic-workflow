using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Worktrees;

/// <summary>Keyboard use of the virtualized rows (<see cref="WorktreesPage"/>, continued; issue 7118).</summary>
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
        if (ContainerOf(e.Source) is { } container)
        {
            KeyboardNavigation.SetTabOnceActiveElement(WorktreeRows, container);
        }
    }

    // why: Tab only finds rows that are built, and no CacheLength promises the next one. The panel builds on when the visible part passes the end of the rows it built,
    // and a control focused in the last of them can stop a few pixels short of that end. So the focused row (it may be scrolled away) and the row Tab goes to are built
    // here, before the window's own handler looks for the next control.
    private void OnRowsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || ContainerOf(e.Source) is not { } container)
        {
            return;
        }

        var row = WorktreeRows.IndexFromContainer(container);
        BuildRow(row);
        var next = row + (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
        if (next >= 0 && next < WorktreeRows.ItemCount && WorktreeRows.ContainerFromIndex(next) is null)
        {
            BuildRow(next);
        }
    }

    private void BuildRow(int index)
    {
        WorktreeRows.ScrollIntoView(index);
        WorktreeRows.UpdateLayout();
    }

    private Control? ContainerOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => WorktreeRows.IndexFromContainer(c) >= 0);

    // The frame of the row at an index, scrolled into view first because a row out of view has no controls; null when there is no such row.
    private Border? FrameOf(int index)
    {
        if (index < 0)
        {
            return null;
        }

        UpdateLayout();   // why: the row may have joined the list a moment ago, and only a measured panel can scroll to it
        BuildRow(index);
        return WorktreeRows.ContainerFromIndex(index)?.GetVisualDescendants().OfType<Border>().FirstOrDefault(static b => string.Equals(b.Name, "WorktreeFrame", StringComparison.Ordinal));
    }
}
