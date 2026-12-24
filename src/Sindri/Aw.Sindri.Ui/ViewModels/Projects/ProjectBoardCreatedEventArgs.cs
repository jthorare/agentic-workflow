namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>Event arguments raised when a project-backed board is created from a project sheet (issue 5524).</summary>
/// <param name="boardId">The newly created board's id.</param>
internal sealed class ProjectBoardCreatedEventArgs(string boardId) : EventArgs
{
    /// <summary>The newly created board's id.</summary>
    internal string BoardId { get; } = boardId;
}
