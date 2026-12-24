using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Views.Projects;

/// <summary>Code-behind for <see cref="ProjectsTriagePanel"/> (#5249): routes row action buttons and the on-call toggle to <see cref="ProjectsTriageViewModel"/> and restores keyboard focus when a row leaves the queue.</summary>
internal sealed partial class ProjectsTriagePanel : UserControl
{
    private ProjectsTriageViewModel? _watched;

    public ProjectsTriagePanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Watch();
    }

    private void Watch()
    {
        if (_watched is { } old)
        {
            old.RowRemoved -= OnRowRemoved;
        }

        _watched = DataContext as ProjectsTriageViewModel;
        if (_watched is { } now)
        {
            now.RowRemoved += OnRowRemoved;
        }
    }

    private void OnRowRemoved(object? sender, ValueEventArgs<int> e) =>
        Dispatcher.UIThread.Post(() => _ = FocusTarget(e.Value)?.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);

    private Button? FocusTarget(int removedIndex)
    {
        if (DataContext is ProjectsTriageViewModel { Rows.Count: > 0 } vm)
        {
            var targetRow = vm.Rows[Math.Clamp(removedIndex, 0, vm.Rows.Count - 1)];
            if (RowButton(targetRow.Key) is { } button)
            {
                return button;
            }
        }

        if (CanFocus(ProjectsTriageBack))
        {
            return ProjectsTriageBack;
        }

        return CanFocus(ProjectsTriageOnCallToggle) ? ProjectsTriageOnCallToggle : null;
    }

    private Button? RowButton(string key) => this.GetVisualDescendants().OfType<Border>()
        .FirstOrDefault(b => b is { IsEffectivelyVisible: true, DataContext: ProjectsTriageRowViewModel row }
            && string.Equals(b.Name, "ProjectsTriageRow", StringComparison.Ordinal)
            && string.Equals(row.Key, key, StringComparison.Ordinal))
        ?.GetVisualDescendants().OfType<Button>()
        .FirstOrDefault(CanFocus);

    private static bool CanFocus(Button? button) => button is { IsEffectivelyVisible: true, IsEnabled: true };

    private void OnToggleOnCall(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ProjectsTriageViewModel vm)
        {
            _ = vm.ToggleOnCall(CancellationToken.None);
        }
    }

    private void OnConnect(object? sender, RoutedEventArgs e) => (DataContext as ProjectsTriageViewModel)?.RequestConnect();

    private void OnBack(object? sender, RoutedEventArgs e) => (DataContext as ProjectsTriageViewModel)?.RequestBack();

    private void OnSendToBoard(object? sender, RoutedEventArgs e) => RunAction(sender, "send_to_board");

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
