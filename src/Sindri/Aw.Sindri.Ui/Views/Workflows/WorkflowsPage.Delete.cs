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
        }
    }

    // the delete notice's ×: the notice goes; focus moves to the page's New workflow button, the next stop, so it is not lost with the button.
    // After the last workflow was deleted the header's button is hidden and the empty state shows its own (#4593)
    private void OnDeletedDismiss(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            page.DismissDeletedNotice();
            _ = (page.ShowsEmpty ? WorkflowsNew : WorkflowsNewHeader).Focus(NavigationMethod.Tab);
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
