using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Projects;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: only ProjectsView.axaml names it, which the analyzer cannot see
/// <summary>The Linear issues to decide on, a card each, and the auto-triage switch under them.</summary>
internal sealed partial class ProjectsTriageView : UserControl
#pragma warning restore MA0182
{
    public ProjectsTriageView()
    {
        InitializeComponent();
    }

    // The search box is the tab's, over every part of it.
    private void OnClearSearch(object? sender, RoutedEventArgs e) =>
        (this.FindAncestorOfType<ProjectsView>()?.DataContext as ProjectsViewModel)?.ClearSearch.Execute(parameter: null);
}
