using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Views.Workflows;

/// <summary>The Workflows page's Test run buttons (<see cref="WorkflowsPage"/>, continued; #3200).</summary>
internal sealed partial class WorkflowsPage
{
#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnTestRun(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.TestRun(withModel: false, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnTestWithModel(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.TestRun(withModel: true, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnActivateAnyway(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.ConfirmActivateAnyway(CancellationToken.None).ConfigureAwait(true);
            FocusLater(WorkflowPause);
        }
    }

    private async void OnTestFirst(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.TestFirst(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void OnActivateCancel(object? sender, RoutedEventArgs e) => CloseActivateConfirm();

    // Enter presses Activate anyway, Esc closes (the confirm's keys line says both). A focused button keeps its own Enter, so only the bare confirm answers it.
    private async void OnActivateConfirmKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not WorkflowsPageViewModel page)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseActivateConfirm();
        }
        else if (e.Key == Key.Enter && e.Source is not Button)
        {
            e.Handled = true;
            await page.ConfirmActivateAnyway(CancellationToken.None).ConfigureAwait(true);
            FocusLater(WorkflowPause);
        }
    }

    private void CloseActivateConfirm()
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            page.CancelActivateConfirm();
            _ = WorkflowActivate.Focus(NavigationMethod.Tab);
        }
    }
#pragma warning restore MA0155
}
