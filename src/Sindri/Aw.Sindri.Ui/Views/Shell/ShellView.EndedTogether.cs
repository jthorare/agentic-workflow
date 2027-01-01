using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The buttons of the line about agents that ended together (<see cref="ShellView"/>, continued).</summary>
internal sealed partial class ShellView
{
    private void OnBringAgentsBack(object? sender, RoutedEventArgs e) => _ = (DataContext as ShellViewModel)?.EndedTogether.BringBack(CancellationToken.None);

    private void OnLeaveAgentsEnded(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.EndedTogether.Dismiss();
}
