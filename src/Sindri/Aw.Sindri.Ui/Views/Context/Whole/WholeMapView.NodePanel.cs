using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Views.Context.Whole;

/// <summary>The node panel's button handlers (<see cref="WholeMapView"/>, continued).</summary>
internal sealed partial class WholeMapView
{
    private void OnNodePanelClose(object? sender, RoutedEventArgs e) => _ = _map?.Panel.Close();

    private void OnNodePanelLaunchRetry(object? sender, RoutedEventArgs e) => _ = _map?.Panel.RetryLaunch();

    private void OnNodePanelRetry(object? sender, RoutedEventArgs e) => _ = _map?.Panel.Retry();

    private void OnNodeSectionRetry(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: NodeSectionViewModel section })
        {
            _ = section.Retry();
        }
    }

    private void OnNodePanelOpenFile(object? sender, RoutedEventArgs e) => _ = _map?.Panel.OpenLocalFile();

    private void OnNodePanelCopyPath(object? sender, RoutedEventArgs e) => _ = _map?.Panel.CopyPath();

    private void OnNodePanelOpenSource(object? sender, RoutedEventArgs e) => _ = _map?.Panel.OpenLink();

    private void OnNodePanelEdge(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: NodeEdgeRowViewModel row })
        {
            row.Jump();

            // The card swaps its edge rows for the next node's, so the focused one leaves the tree; the close button stays, and Esc and Tab keep working from it.
            _ = WholeNodeClose.Focus(NavigationMethod.Tab);
        }
    }
}
