using Avalonia.Interactivity;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The Jobs page and the window (<see cref="ShellWindow"/>, continued): System's link goes to it.</summary>
internal sealed partial class ShellWindow
{
    private void OnJobsLink(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.GoTo(PageId.Jobs);

    // Start Sindri and Retry on the Not running card (first-run spec §4.1).
    private void OnStartSindri(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.Start.Start();

    // Use this computer on the Not running card, while the app shows a remote host it can't reach.
    private void OnUseThisComputer(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.UseHost(host: null);

    // Memory is not a tab either: System's link goes to it.
    private void OnMemoryLink(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.GoTo(PageId.Memory);

    // Resources is not a tab either: System's link goes to it.
    private void OnResourcesLink(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.GoTo(PageId.Resources);

    // Worktrees is not a tab either: System's link goes to it.
    private void OnWorktreesLink(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.GoTo(PageId.Worktrees);
}
