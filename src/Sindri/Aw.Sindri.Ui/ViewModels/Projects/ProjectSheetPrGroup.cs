namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>One state group of open PRs in a project's sheet (#2971).</summary>
internal sealed class ProjectSheetPrGroup
{
    internal ProjectSheetPrGroup(string state, string heading, IReadOnlyList<ProjectSheetPrItem> prs)
    {
        (State, Heading, Prs) = (state, heading, prs);
    }

    /// <summary>The served PR state key.</summary>
    public string State { get; }

    /// <summary>The group's heading ("CI red", "Waiting on review", …).</summary>
    public string Heading { get; }

    /// <summary>The open PRs in this state.</summary>
    public IReadOnlyList<ProjectSheetPrItem> Prs { get; }
}
