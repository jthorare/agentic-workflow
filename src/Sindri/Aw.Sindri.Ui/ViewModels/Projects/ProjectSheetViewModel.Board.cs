using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>Creating a project-backed board directly from a Linear project's sheet (<see cref="ProjectSheetViewModel"/>, continued; issue 5524).</summary>
internal sealed partial class ProjectSheetViewModel
{
    /// <summary>Raised with the created board id after "Create board" succeeds so the shell navigates straight to Work -> Board.</summary>
    internal event EventHandler<ProjectBoardCreatedEventArgs>? BoardCreated;

    /// <summary>True when a Linear-backed (led or attached, not hidden) project can create a project-backed board.</summary>
    public bool CanCreateBoard { get; private set => Set(ref field, value); }

#pragma warning disable CA1822, MA0041 // fixed word is a property because the view binds it
    /// <summary>"Create board" action button text.</summary>
    public string CreateBoardText => Labels.ProjectCreateBoard;
#pragma warning restore CA1822, MA0041

    /// <summary>Creates a Sindri board backed by this Linear project and notifies the shell to open it.</summary>
    internal async Task CreateBoard(CancellationToken cancellationToken)
    {
        if (!CanCreateBoard || IsSaving || _url is not { } url || _one is not { } one)
        {
            return;
        }

        IsSaving = true;
        SaveError = string.Empty;
        IsConflict = false;
        try
        {
            var rawName = UntrustedText.Line(one.Project.Name);
            var name = rawName.Length > 80 ? rawName[..80].TrimEnd() : rawName;
            var created = await Api.CreateBoard(url, new CreateBoardBody(name, ProjectKey: one.Project.Id), cancellationToken).ConfigureAwait(true);
            if (created.IsError)
            {
                SaveError = Labels.BoardActionFailed("create the board", created.Error);
                return;
            }

            Announcement = Labels.ProjectBoardCreated(name);
            BoardCreated?.Invoke(this, new ProjectBoardCreatedEventArgs(created.Value.Board?.Id ?? string.Empty));
        }
        finally
        {
            IsSaving = false;
        }
    }
}
