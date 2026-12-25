namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>A project sheet's issue count asked to open Work → Linear filtered to this project (#2971).</summary>
internal sealed class ProjectIssuesRequestedEventArgs : EventArgs
{
    internal ProjectIssuesRequestedEventArgs(string projectId, string projectName)
    {
        (ProjectId, ProjectName) = (projectId, projectName);
    }

    /// <summary>The Linear project id (without the linear:project/ prefix).</summary>
    public string ProjectId { get; }

    /// <summary>The project's display name for the filter bar.</summary>
    public string ProjectName { get; }
}
