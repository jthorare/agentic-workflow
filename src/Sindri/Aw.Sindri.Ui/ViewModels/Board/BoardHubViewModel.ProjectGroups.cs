using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Collapsible Linear project grouping on the board (<see cref="BoardHubViewModel"/>, continued; issue 5253).</summary>
internal sealed partial class BoardHubViewModel
{
    public ObservableCollection<BoardProjectGroupViewModel> ProjectGroups { get; } = [];

    public bool IsGroupedByProject { get; private set => Set(ref field, value); }

    public bool ShowsFlatColumns => HasBoard && !IsGroupedByProject;

    public bool ShowsProjectGroups => HasBoard && IsGroupedByProject;

    public bool IsProjectDataStale { get; private set => Set(ref field, value); }

    public string ProjectDataStaleText { get; private set => Set(ref field, value); } = string.Empty;

    internal void ToggleGroupByProject() => SetGroupByProject(!IsGroupedByProject);

    internal void SetGroupByProject(bool on)
    {
        if (on == IsGroupedByProject)
        {
            throw new NotSupportedException("red: #5253");
        }

        throw new NotSupportedException("red: #5253");
    }

    internal void ToggleProjectGroup(string groupId)
    {
        ArgumentNullException.ThrowIfNull(groupId);
        if (ProjectGroups.Count == 0)
        {
            throw new NotSupportedException("red: #5253");
        }

        throw new NotSupportedException("red: #5253");
    }
}
