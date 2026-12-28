using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Worktrees;

/// <summary>Keyboard use of the virtualized rows (<see cref="WorktreesPage"/>, continued; issue 7118).</summary>
internal sealed partial class WorktreesPage
{
    private TopLevel? _window;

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

    // why the window: Tab can come into the rows from any control of it, and its own handler has already moved the focus when a key bubbles up to it
    private void FollowTab(TopLevel? window)
    {
        _window?.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        _window = window;
        _window?.AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    // why: the row that had the focus last is where Avalonia's Tab comes back into the rows, also when that row is no longer built, and then the key does nothing.
    // So that row is forgotten once the focus is outside. Tab comes in at the first row in view, Shift+Tab at the last row of the list, which is built for it.
    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || !IsEffectivelyVisible || _window?.FocusManager is not { } focus || ContainerOf(focus.GetFocusedElement()) is not null)
        {
            return;
        }

        WorktreeRows.ClearValue(KeyboardNavigation.TabOnceActiveElementProperty);
        var back = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (ContainerOf(focus.FindNextElement(back ? NavigationDirection.Previous : NavigationDirection.Next)) is not null)
        {
            KeyboardNavigation.SetTabOnceActiveElement(WorktreeRows, back ? LastRow() : FirstRowInView());
        }
    }

    private Control? LastRow()
    {
        BuildRow(WorktreeRows.ItemCount - 1);
        return WorktreeRows.ContainerFromIndex(WorktreeRows.ItemCount - 1);
    }

    private Control? FirstRowInView() =>
        this.FindAncestorOfType<ScrollViewer>() is { } scroll
            ? WorktreeRows.GetRealizedContainers().Where(c => c.TranslatePoint(new Point(0, c.Bounds.Height), scroll)?.Y > 0).MinBy(WorktreeRows.IndexFromContainer)
            : null;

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
