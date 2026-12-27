using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Views.Agents;

/// <summary>The Agents page's state buttons (<see cref="AgentsPage"/>, continued): Workflows on empty, Restart on unreadable, and Try again on stale, problem or unavailable.</summary>
internal sealed partial class AgentsPage
{
    private void OnWorkflows(object? sender, RoutedEventArgs e) => Page?.RequestWorkflows();

    private void OnRestart(object? sender, RoutedEventArgs e) => Page?.Restart.Request();

#pragma warning disable MA0155 // why: an Avalonia RoutedEvent handler returns void, so it can only be async void
    private async void OnRetry(object? sender, RoutedEventArgs e)
    {
        if (Page is { } page)
        {
            await page.Retry(CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
