using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Workflows;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Views.Workflows;

#pragma warning disable MA0182 // why: ShellView.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The Workflows page, continued (#3683): the list's columns follow its width, the runs table's filters and Compare, and Edit step on a failed step.</summary>
internal sealed partial class WorkflowsPage
{
    // The columns that fit: Next run drops first, then the strip shortens and Trigger drops.
    private void WatchListWidth()
    {
        WorkflowsListLevel.SizeChanged += (_, e) =>
        {
            if (DataContext is WorkflowsPageViewModel page)
            {
                page.SetListWidth(e.NewSize.Width);
            }
        };
        DataContextChanged += (_, _) =>
        {
            if (DataContext is WorkflowsPageViewModel page && WorkflowsListLevel.Bounds.Width > 0)
            {
                page.SetListWidth(WorkflowsListLevel.Bounds.Width);
            }
        };
        RunStepCards.AddHandler(KeyDownEvent, (_, e) => _ = RowKeys.HandleVisible(RunStepCards, e, static c => c is Border b && b.Classes.Contains("item-row")), RoutingStrategies.Tunnel);
    }

    private void OnClearRunFilters(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            page.Runs.ClearFilters();
        }
    }

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    // The row is the focus stop: Enter or Space on it (not on a control inside it, such as the compare tick box) opens the run, as clicking its time does (#3360).
    private async void OnRunRowKey(object? sender, KeyEventArgs e)
    {
        if (e.Source == sender && e.Key is Key.Enter or Key.Space && DataContext is WorkflowsPageViewModel page && sender is Control { DataContext: RunRowViewModel row })
        {
            e.Handled = true;
            var open = page.OpenRun(row.Id, CancellationToken.None);
            FocusLater(WorkflowsBack);
            await open.ConfigureAwait(true);
        }
    }

    private async void OnCompare(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.OpenCompare(CancellationToken.None).ConfigureAwait(true);
            FocusLater(WorkflowsBack);   // Esc then goes back to the runs
        }
    }

    private async void OnEditFailedStep(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: NodeRunViewModel node })
        {
            await node.EditStep(CancellationToken.None).ConfigureAwait(true);
        }
    }

    // Enter on a focused run row opens that run, matching clicking its time button (#2951).
    private async void OnRunRowKey(object? sender, KeyEventArgs e)
    {
        if (ReferenceEquals(e.Source, sender) && e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && DataContext is WorkflowsPageViewModel page && sender is Control { DataContext: RunRowViewModel row })
        {
            e.Handled = true;
            var open = page.OpenRun(row.Id, CancellationToken.None);
            FocusLater(WorkflowsBack);
            await open.ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
