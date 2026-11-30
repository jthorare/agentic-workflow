using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Views.Workflows;

/// <summary>The Workflows page's Delete confirm (<see cref="WorkflowsPage"/>, continued; Workflows page spec §4.9): the ⋯ menu item, the confirm's buttons and its keys.</summary>
internal sealed partial class WorkflowsPage
{
#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    // the ⋯ menu's Delete: opens the confirm, focus on Cancel so a stray Enter deletes nothing
    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            page.RequestDelete();
            Dispatcher.UIThread.Post(() => _ = WorkflowDeleteCancel.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
    }

    private void OnDeleteCancel(object? sender, RoutedEventArgs e) => CloseDeleteConfirm();

    private async void OnDeleteYes(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.ConfirmDelete(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnDeletePause(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.PauseFromDelete(CancellationToken.None).ConfigureAwait(true);
            _ = WorkflowDeleteCancel.Focus(NavigationMethod.Tab);   // the off form shows in place; focus starts on Cancel again
        }
    }

    private async void OnDeleteOpenRun(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.OpenDeleteRun(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnDeleteCancelRun(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.CancelDeleteRun(CancellationToken.None).ConfigureAwait(true);
            if (page.IsDeleteOffForm)
            {
                _ = WorkflowDeleteCancel.Focus(NavigationMethod.Tab);   // the pressed button left with its form; focus starts on Cancel again
            }
            else
            {
                Dispatcher.UIThread.Post(() => RefocusCancelRun(page), DispatcherPriority.Loaded);   // after the button's IsEnabled binding ran
            }
        }
    }

    // A refused or unsure cancel keeps the run form. The pressed button was off while its call was on the way, and a focused button that goes off can drop focus:
    // with none, Esc and Tab no longer reach the confirm. Focus returns to the button, unless the person moved it meanwhile or the form is gone (#4682).
    private void RefocusCancelRun(WorkflowsPageViewModel page)
    {
        if (page.IsDeleteInFlightForm && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null)
        {
            _ = WorkflowDeleteCancelRun.Focus(NavigationMethod.Tab);
        }
    }

    // the delete notice's ×: the notice goes; focus moves to the page's New workflow button, the next stop, so it is not lost with the button.
    // After the last workflow was deleted the header's button is hidden and the empty state shows its own (#4593)
    private void OnDeletedDismiss(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            page.DismissDeletedNotice();
            FocusNewWorkflow(page);
            page.PropertyChanged -= OnListReadAfterDismiss;
            if (page.IsListReadOnTheWay)
            {
                page.PropertyChanged += OnListReadAfterDismiss;   // the list read after the delete is still on the way: the pick is made again when it lands (#4659)
            }
        }
    }

    private void FocusNewWorkflow(WorkflowsPageViewModel page) => _ = (page.ShowsEmpty ? WorkflowsNew : WorkflowsNewHeader).Focus(NavigationMethod.Tab);

    // Once, when the list read that was on the way at the × has answered. It listens only while that read is out: a handler left on after it would move focus at
    // some later, unrelated read (#4682). When focus is still on a New workflow button (or the button it was on just hid and left none), it goes to the one that
    // shows now; focus the person moved elsewhere stays where it is. Posted, so the buttons' IsVisible bindings ran first. While the New workflow form is open the
    // person acted, so nothing is moved.
    private void OnListReadAfterDismiss(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not WorkflowsPageViewModel page || page.IsListReadOnTheWay || !string.Equals(e.PropertyName, nameof(WorkflowsPageViewModel.IsListReadOnTheWay), StringComparison.Ordinal))
        {
            return;
        }

        page.PropertyChanged -= OnListReadAfterDismiss;
        if (!page.IsCreating)
        {
            Dispatcher.UIThread.Post(() => RefocusNewWorkflow(page), DispatcherPriority.Loaded);
        }
    }

    private void RefocusNewWorkflow(WorkflowsPageViewModel page)
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is null || ReferenceEquals(focused, WorkflowsNewHeader) || ReferenceEquals(focused, WorkflowsNew))
        {
            FocusNewWorkflow(page);
        }
    }

    // Esc closes the confirm; Ctrl+Enter presses Delete in the off form (the footer says both)
    private async void OnDeleteConfirmKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not WorkflowsPageViewModel page)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseDeleteConfirm();
        }
        else if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control) && page.CanConfirmDelete)
        {
            e.Handled = true;
            await page.ConfirmDelete(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void CloseDeleteConfirm()
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            page.CancelDelete();
            if (!page.IsConfirmingDelete)
            {
                _ = WorkflowMore.Focus(NavigationMethod.Tab);
            }
        }
    }
#pragma warning restore MA0155
}
