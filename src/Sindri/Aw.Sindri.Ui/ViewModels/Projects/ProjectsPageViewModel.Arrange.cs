using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The Projects page's layout (<see cref="ProjectsPageViewModel"/>, continued; issue 3717): laying the last list out into groups, folds, tab counts and the empty state.</summary>
internal sealed partial class ProjectsPageViewModel
{
    private void WatchFolds()
    {
        Watch(Finished);
        Watch(Hidden);
        void Watch(ProjectFoldViewModel fold) => fold.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ProjectFoldViewModel.IsOpen), StringComparison.Ordinal))
            {
                UpdateHasRows();
            }
        };
    }

    // Lays the last list out for the view, sort and grouping in force: the groups, the folds on Projects, the tabs' counts and the empty state.
    private void Arrange()
    {
        if (_list is not { } list)
        {
            return;
        }

        Triage.Filter(Query);
        var inView = InViewSorted(list);
        var rows = Searched(inView);
        Patch.To(Groups, BuildGroups(rows));
        ShowFolds(list);
        CountTabs(list);
        HasRows = rows.Count > 0 || FoldsShowRows;
        ShowsFactsMissing = FactsMissing && !IsTriageView;
        OnChanged(nameof(ShowsEmptyBlock));
        OnChanged(nameof(ShowsLinearNote));
        OnChanged(nameof(HasNotices));
        ShowEmptyView(empty: !IsEmptyBlock && !IsTriageView && View != ProjectView.All && inView.Count == 0 && Query.Length == 0);
        var (searchable, searchTotal, searchFound) = SearchScope(list, inView, rows);
        ShowSearch(searchable, searchTotal, searchFound);
        Reselect();
        Laid?.Invoke(this, EventArgs.Empty);
    }

    private (IReadOnlyList<ProjectCardView> Cards, int Total, int Found) SearchScope(ProjectList list, IReadOnlyList<ProjectCardView> inView, IReadOnlyList<ProjectCardView> rows)
    {
        if (IsTriageView)
        {
            return ([], Triage.TotalCount, Triage.Rows.Count);
        }

        if (View != ProjectView.All)
        {
            return (inView, inView.Count, rows.Count);
        }

        ProjectCardView[] all = [.. inView, .. list.Finished, .. list.Hidden];
        return (all, all.Length, rows.Count + Finished.Count + Hidden.Count);
    }

    private bool FoldsShowRows => (Finished.IsOpen && Finished.Count > 0) || (Hidden.IsOpen && Hidden.Count > 0);

    private void UpdateHasRows()
    {
        HasRows = Groups.Any(g => g.Count > 0) || FoldsShowRows;
        ShowKeyHints();
    }

    private IReadOnlyList<ProjectCardView> InViewSorted(ProjectList list) =>
        View == ProjectView.Triage ? [] : ProjectRows.Sorted(list.Projects.Where(c => ProjectRows.InView(View, c)), Sort);

    private List<ProjectGroupViewModel> BuildGroups(IReadOnlyList<ProjectCardView> rows)
    {
        var grouping = ProjectRows.Shown(Grouping, FactsMissing);
        var groups = new List<ProjectGroupViewModel>();
        foreach (var planned in ProjectRows.Grouped(rows, Grouping, FactsMissing))
        {
            var key = $"{grouping}:{planned.Key}";
            if (!_groups.TryGetValue(key, out var group))
            {
                group = _groups[key] = new ProjectGroupViewModel(planned.Heading);
            }

            group.Hint = grouping == ProjectGrouping.Health && groups.Count == 0 ? Labels.ProjectsHealthHint : string.Empty;
            group.Show([.. planned.Cards.Select(RowCard)]);
            groups.Add(group);
        }

        return groups;
    }

    private void ShowFolds(ProjectList list)
    {
        var all = View == ProjectView.All;
        Finished.Show(all ? [.. Searched(ProjectRows.Sorted(list.Finished, Sort)).Select(RowCard)] : []);
        Hidden.Show(all ? [.. Searched(ProjectRows.Sorted(list.Hidden, Sort)).Select(RowCard)] : []);
        var query = all ? Query : string.Empty;
        Finished.SetSearchOpen(query);
        Hidden.SetSearchOpen(query);
    }

    private void CountTabs(ProjectList list)
    {
        foreach (var tab in Tabs)
        {
            tab.ShowsCount = tab.View != ProjectView.NeedsMe || !FactsMissing;
            tab.Count = tab.View switch
            {
                ProjectView.All => list.Projects.Count + list.Finished.Count,   // the cards the answer holds, open and finished; hidden ones are not counted
                ProjectView.Triage => Triage.TotalCount,
                ProjectView.NeedsMe or ProjectView.MyWork => list.Projects.Count(c => ProjectRows.InView(tab.View, c)),
                _ => 0,
            };
        }

        if (IsTriageView)
        {
            ShowSearch([], Triage.TotalCount, Triage.Rows.Count);
        }
    }

    private void ShowEmptyView(bool empty)
    {
        IsViewEmpty = empty;
        (ViewEmptyTitle, ViewEmptyBody, ViewEmptyAction, ViewEmptyKey) = !empty ? (string.Empty, string.Empty, string.Empty, string.Empty) : View switch
        {
            ProjectView.NeedsMe => (Labels.ProjectsNeedsMeEmptyTitle, Labels.ProjectsNeedsMeEmptyBody, Labels.ProjectsOpenAll, "3"),
            ProjectView.MyWork => (Labels.ProjectsMyWorkEmptyTitle, Labels.ProjectsMyWorkEmptyBody, Labels.ProjectsOpenAll, "3"),
            ProjectView.Triage or ProjectView.All => (Labels.ProjectsTriageClearTitle, Labels.ProjectsTriageClearBody, Labels.ProjectsBackToNeedsMe, "1"),
            _ => (Labels.ProjectsTriageClearTitle, Labels.ProjectsTriageClearBody, Labels.ProjectsBackToNeedsMe, "1"),
        };
        ShowKeyHints();
    }
}
