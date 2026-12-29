namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>A project sheet's issue count asked to open Work → Linear filtered to this project (#2971).</summary>
internal sealed class ProjectIssuesRequestedEventArgs(string projectId, string projectName) : EventArgs
{
    /// <summary>The Linear project id (without the linear:project/ prefix).</summary>
    public string ProjectId { get; } = projectId;

    /// <summary>The project's display name for the filter bar.</summary>
    public string ProjectName { get; } = projectName;
}
