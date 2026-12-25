using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One state group of open PRs in a project's sheet (#2971), kept by state across refreshes so unchanged rows keep focus.</summary>
internal sealed class ProjectSheetPrGroup(string heading)
{
    /// <summary>The group's heading ("CI red", "Waiting on review", …).</summary>
    public string Heading { get; } = heading;

    /// <summary>The open PRs in this state, patched in place.</summary>
    public ObservableCollection<ProjectSheetPrItem> Prs { get; } = [];

    /// <summary>Updates the group's rows in place.</summary>
    internal void Show(IReadOnlyList<ProjectSheetPrItem> prs) => Patch.To(Prs, prs);
}
