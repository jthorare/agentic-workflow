using Avalonia;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>Collapsible Linear project group events (<see cref="BoardView"/>, continued; issue 5253).</summary>
internal sealed partial class BoardView
{
    private void OnToggleGroupByProject(object? sender, RoutedEventArgs e)
    {
        Hub?.ToggleGroupByProject();
    }

    private void OnToggleProjectGroup(object? sender, RoutedEventArgs e)
    {
        if (sender is StyledElement { DataContext: BoardProjectGroupViewModel g })
        {
            Hub?.ToggleProjectGroup(g.GroupId);
        }
    }
#pragma warning disable MA0155 // why: Avalonia RoutedEvent handler must be async void
    private async void OnOpenProjectLink(object? sender, RoutedEventArgs e)
    {
        if (sender is StyledElement { DataContext: BoardProjectGroupViewModel { Link: { } link } } && Hub is { } hub)
        {
            _ = await hub.LinkLaunch.Open(link, CancellationToken.None).ConfigureAwait(true);
        }
    }
#pragma warning restore MA0155
}
