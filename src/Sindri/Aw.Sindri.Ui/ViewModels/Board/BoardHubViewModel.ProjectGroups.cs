using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Collapsible Linear project grouping on the board (<see cref="BoardHubViewModel"/>, continued; issue 5253).</summary>
internal sealed partial class BoardHubViewModel
{
    private readonly HashSet<string> _foldedProjectGroups = new(StringComparer.Ordinal);
    public ObservableCollection<BoardProjectGroupViewModel> ProjectGroups { get; } = [];
    public bool IsGroupedByProject { get; private set => Set(ref field, value); }
    public bool ShowsFlatColumns => HasBoard && !ShowsProjectGroups;
    // why: with no group there is nothing to draw, and the columns hold "No cards" and "+ Add card"
    public bool ShowsProjectGroups => HasBoard && IsGroupedByProject && ProjectGroups.Count > 0;
    public bool IsProjectDataStale { get; private set => Set(ref field, value); }
    public string ProjectDataStaleText { get; private set => Set(ref field, value); } = string.Empty;
#pragma warning disable CA1822, MA0041 // fixed word is a property because the view binds it
    public string GroupByProjectText => Labels.BoardGroupByProject;
#pragma warning restore CA1822, MA0041
    public string GroupByProjectName => Labels.BoardGroupByProjectName(IsGroupedByProject);
    internal void ToggleGroupByProject() => SetGroupByProject(!IsGroupedByProject);

    internal void SetGroupByProject(bool on)
    {
        if (IsGroupedByProject != on)
        {
            IsGroupedByProject = on;
            Changed(nameof(ShowsFlatColumns), nameof(ShowsProjectGroups), nameof(GroupByProjectName));
            _ = _preferences.Update(p => p with { BoardGroups = new BoardGroupPrefs(IsGroupedByProject, [.. _foldedProjectGroups]) });
        }
    }

    internal void ToggleProjectGroup(string groupId)
    {
        ArgumentNullException.ThrowIfNull(groupId);
        var key = (_board ?? string.Empty) + "|" + groupId;
        var folded = !_foldedProjectGroups.Remove(key) && _foldedProjectGroups.Add(key);
        ProjectGroups.FirstOrDefault(g => string.Equals(g.GroupId, groupId, StringComparison.Ordinal))?.SetCollapsed(folded);
        _ = _preferences.Update(p => p with { BoardGroups = new BoardGroupPrefs(IsGroupedByProject, [.. _foldedProjectGroups]) });
    }

    private void RestoreProjectGroups(BoardGroupPrefs? prefs)
    {
        _foldedProjectGroups.Clear();
        _foldedProjectGroups.UnionWith(prefs?.Folded ?? []);
        IsGroupedByProject = prefs?.ByProject == true;
        foreach (var g in ProjectGroups)
        {
            g.SetCollapsed(_foldedProjectGroups.Contains((_board ?? string.Empty) + "|" + g.GroupId));
        }

        Changed(nameof(ShowsFlatColumns), nameof(ShowsProjectGroups), nameof(GroupByProjectName));
    }

    private void ShowProjectGroups(ComposedBoardView composed, IReadOnlyList<BoardCardViewModel> allCards)
    {
        var grouping = composed.ProjectGroups ?? FallbackGrouping(allCards);
        var byId = allCards.ToDictionary(static c => c.Id, StringComparer.Ordinal);
        var served = grouping.Groups ?? [];
        var shared = SharedNames(served);
        Patch.To(ProjectGroups, [.. served.Select(g => BuildGroupVm(g, byId, shared))]);
        (IsProjectDataStale, ProjectDataStaleText) = (grouping.Stale, grouping.Stale ? (BoardText.Clean(grouping.StaleReason) is { Length: > 0 } r ? r : Labels.BoardProjectStaleDefault) : string.Empty);
    }

    private BoardProjectGroupViewModel BuildGroupVm(BoardProjectGroupView g, Dictionary<string, BoardCardViewModel> byId, HashSet<string> shared)
    {
        var id = g.Key ?? BoardProjectGroupViewModel.UngroupedId;
        var vm = ProjectGroups.FirstOrDefault(x => string.Equals(x.GroupId, id, StringComparison.Ordinal)) ?? new BoardProjectGroupViewModel(id, g.Key);
        vm.Show(g, GroupTitle(g, shared), [.. (g.Cards ?? []).Concat(g.PrOnly ?? []).Concat(g.SessionOnly ?? []).Select(k => byId.GetValueOrDefault(k)).OfType<BoardCardViewModel>()], _foldedProjectGroups.Contains((_board ?? string.Empty) + "|" + id), (FiltersLeftBehind, FilterQuery));
        return vm;
    }

    private static BoardProjectGroupingView FallbackGrouping(IReadOnlyList<BoardCardViewModel> cards) => new(cards.Count > 0 ? [new BoardProjectGroupView(Key: null, Name: null, [.. cards.Select(static c => c.Id)], [], cards.Count(static c => !c.IsDoneColumn), cards.Count(static c => c.IsDoneColumn), MergedPrs: 0, BlockedDecisions: 0)] : [], Stale: false);
    private static HashSet<string> SharedNames(IReadOnlyList<BoardProjectGroupView> groups) => new(groups.Where(static g => g.Key is not null).Select(static g => BoardText.Clean(g.Name)).Where(static n => n.Length > 0).GroupBy(static n => n, StringComparer.OrdinalIgnoreCase).Where(static g => g.Skip(1).Any()).Select(static g => g.Key), StringComparer.OrdinalIgnoreCase);
    private static string GroupTitle(BoardProjectGroupView g, HashSet<string> shared) => g.Key is null ? Labels.BoardProjectUngrouped : BoardText.Clean(g.Name) is not { Length: > 0 } n ? ShortProjectKey(g.Key) : shared.Contains(n) ? $"{n} ({ShortProjectKey(g.Key)})" : n;
}
