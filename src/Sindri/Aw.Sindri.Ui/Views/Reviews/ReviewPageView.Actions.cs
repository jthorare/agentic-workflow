using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

#pragma warning disable CA1001 // why: StopActionRun disposes the source when the view leaves the tree
/// <summary>The custom buttons of the review bar (#5525 R3): a press runs one through Sindri, and the edit form adds and removes them.</summary>
internal sealed partial class ReviewPageView
{
    private CancellationTokenSource? _actionRun;
#pragma warning restore CA1001

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnReviewChange(object? sender, RoutedEventArgs e)
    {
        if (Page is { } page)
        {
            await page.Findings.Review(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async void OnRunAction(object? sender, RoutedEventArgs e)
    {
        if (Page is not { } page || (sender as Control)?.DataContext is not ReviewActionButtonViewModel button)
        {
            return;
        }

        _actionRun?.Cancel();
        _actionRun?.Dispose();
        var run = _actionRun = new CancellationTokenSource();
        try
        {
            await page.Actions.Run(button, run.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // why: leaving the page ends the run's wait; Sindri's script keeps its own 60 s limit
        }
    }

#pragma warning restore MA0155

    private void OnToggleActionEdit(object? sender, RoutedEventArgs e) => Page?.Actions.ToggleEditing();

    private void OnAddAction(object? sender, RoutedEventArgs e) => Page?.Actions.Add();

    private void OnRemoveAction(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ReviewActionButtonViewModel button })
        {
            Page?.Actions.Remove(button);
        }
    }

    private void StopActionRun()
    {
        _actionRun?.Cancel();
        _actionRun?.Dispose();
        _actionRun = null;
    }
}
