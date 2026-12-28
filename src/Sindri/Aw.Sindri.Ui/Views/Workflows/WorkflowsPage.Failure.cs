using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Views.Workflows;

#pragma warning disable MA0182 // why: ShellView.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The Workflows page, continued (#3304): the copy button of a failed run's fix.</summary>
internal sealed partial class WorkflowsPage
{
#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnCopyRunFix(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel { Run.Failure: { } failure })
        {
            await failure.CopyFix(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRerunFailedStep(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel { Run.Failure: { } failure })
        {
            await failure.Rerun(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRunNewerRevision(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel { Run.Failure: { } failure })
        {
            await failure.RunNewer(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRerunStep(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: NodeRunViewModel node })
        {
            await node.Rerun(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnOpenRerunSource(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel { Run.HasRerunOf: true } page)
        {
            await page.OpenRun(page.Run.RerunOfId, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void OnOpenPullRequest(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel { Run.PullRequestUrl: { } url })
        {
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(url);
        }
    }

    private async void OnOpenReusedSource(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: NodeRunViewModel { IsReused: true } row } && DataContext is WorkflowsPageViewModel page)
        {
            await page.OpenRun(row.ReusedFromId, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnOpenFailedStep(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WorkflowsPageViewModel page)
        {
            await page.OpenFailedStep(CancellationToken.None).ConfigureAwait(true);
            if (page.IsSettingsOpen)
            {
                FocusEditorField();   // the sheet opened on the failed step: the keyboard goes into it
            }
            else if (page.IsRun && page.Run.Failure is { CanOpen: false })
            {
                Dispatcher.UIThread.Post(RefocusAfterOpenOff, DispatcherPriority.Loaded);   // after the button's IsEnabled binding ran
            }
        }
    }
#pragma warning restore MA0155

    // The called run is gone, so "Open that run" went off and the note shows under it. A focused button that goes off drops focus (#4682): with none, Tab and Esc reach nothing.
    // Focus goes to the crumb, the way out of this run to the run's workflow, unless the person moved it or left the run page meanwhile (#4693).
    private void RefocusAfterOpenOff()
    {
        if (DataContext is WorkflowsPageViewModel { IsRun: true } && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null && WorkflowsBack.IsEffectivelyVisible)
        {
            _ = WorkflowsBack.Focus(NavigationMethod.Tab);
        }
    }
}
#pragma warning restore MA0182
