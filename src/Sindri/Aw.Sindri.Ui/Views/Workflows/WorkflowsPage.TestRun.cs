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
#pragma warning restore MA0155
}
