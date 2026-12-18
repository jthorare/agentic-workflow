using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Views.Projects;

/// <summary>Code-behind for <see cref="ProjectsTriagePanel"/> (#5249): routes row action buttons and the on-call toggle to <see cref="ProjectsTriageViewModel"/>.</summary>
internal sealed partial class ProjectsTriagePanel : UserControl
{
    public ProjectsTriagePanel()
    {
        InitializeComponent();
    }

    private void OnToggleOnCall(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ProjectsTriageViewModel vm)
        {
            _ = vm.ToggleOnCall(CancellationToken.None);
        }
    }

    private void OnConnect(object? sender, RoutedEventArgs e) => (DataContext as ProjectsTriageViewModel)?.RequestConnect();

    private void OnBack(object? sender, RoutedEventArgs e) => (DataContext as ProjectsTriageViewModel)?.RequestBack();

    private void OnStartBugToPr(object? sender, RoutedEventArgs e) => RunAction(sender, "accept_and_start");

    private void OnAccept(object? sender, RoutedEventArgs e) => RunAction(sender, "accept");

    private void OnSnooze(object? sender, RoutedEventArgs e) => RunAction(sender, "snooze");

    private void OnDuplicate(object? sender, RoutedEventArgs e) => RunAction(sender, "duplicate");

    private void OnDecline(object? sender, RoutedEventArgs e) => RunAction(sender, "decline");

    private void RunAction(object? sender, string action)
    {
        if (sender is Control { DataContext: ProjectsTriageRowViewModel row } && DataContext is ProjectsTriageViewModel vm)
        {
            _ = vm.Act(row, action, CancellationToken.None);
        }
    }
}
