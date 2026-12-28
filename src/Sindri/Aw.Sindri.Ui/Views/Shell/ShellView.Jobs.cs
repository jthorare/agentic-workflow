using Avalonia.Interactivity;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>The Jobs page and the window (<see cref="ShellView"/>, continued): System's link goes to it.</summary>
internal sealed partial class ShellView
{
    private void OnJobsLink(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.GoTo(PageId.Jobs);

    // Start Sindri and Retry on the Not running card (first-run spec §4.1).
    private void OnStartSindri(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.Start.Start();

    // Copy on the card of a restart whose old Sindri does not end.
    private void OnCopyStuck(object? sender, RoutedEventArgs e) => _ = (DataContext as ShellViewModel)?.Start.CopyStuck();

    // Restart Sindri in the Unreadable banner.
    private void OnRestartSindri(object? sender, RoutedEventArgs e) => _ = (DataContext as ShellViewModel)?.RestartSindri();

    // Refresh in the Not responding banner, as the top bar's.
    private void OnBannerRefresh(object? sender, RoutedEventArgs e) => _ = (DataContext as ShellViewModel)?.Health.Refresh(CancellationToken.None);

    // Memory is not a tab either: System's link goes to it.
    private void OnMemoryLink(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.GoTo(PageId.Memory);

    // Resources is not a tab either: System's link goes to it.
    private void OnResourcesLink(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.GoTo(PageId.Resources);

    // The Workshop is not a tab either: System's link goes to it.
    private void OnWorkshopLink(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.GoTo(PageId.Workshop);

    // Worktrees is not a tab either: System's link goes to it.
    private void OnWorktreesLink(object? sender, RoutedEventArgs e) => (DataContext as ShellViewModel)?.GoTo(PageId.Worktrees);
}
