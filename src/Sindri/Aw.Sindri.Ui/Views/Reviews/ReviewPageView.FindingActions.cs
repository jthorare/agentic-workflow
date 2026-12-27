using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

/// <summary>A person's presses on a finding (<see cref="ReviewPageView"/>, continued; issue 6742).</summary>
internal sealed partial class ReviewPageView
{
    private static ReviewFindingViewModel? FindingOf(object? sender) => (sender as Control)?.DataContext as ReviewFindingViewModel;

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnPostFinding(object? sender, RoutedEventArgs e)
    {
        if (Page is { } page && FindingOf(sender) is { } finding)
        {
            await page.Findings.Post(finding, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void OnEditFinding(object? sender, RoutedEventArgs e) => FindingOf(sender)?.Edit();

    private async void OnDismissFinding(object? sender, RoutedEventArgs e)
    {
        if (Page is { } page && FindingOf(sender) is { } finding)
        {
            await page.Findings.Dismiss(finding).ConfigureAwait(true);
        }
    }

    private async void OnUndoFinding(object? sender, RoutedEventArgs e)
    {
        if (Page is { } page && FindingOf(sender) is { } finding)
        {
            await page.Findings.Undo(finding).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
