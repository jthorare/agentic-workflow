using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's linked issue/PR counts, progress line and grouped open PRs (<see cref="ProjectSheetViewModel"/>, continued; #2971).</summary>
internal sealed partial class ProjectSheetViewModel
{
    private readonly Dictionary<string, ProjectSheetPrGroup> _prGroups = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ProjectSheetPrItem> _prItems = new(StringComparer.Ordinal);

    /// <summary>The issues count asked to open Work → Linear filtered to this project.</summary>
    internal event EventHandler<ProjectIssuesRequestedEventArgs>? IssuesRequested;

    /// <summary>The PRs count or an open PR row asked to open that PR's review page.</summary>
    internal event EventHandler<ProjectPrRequestedEventArgs>? PrRequested;

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The open PRs section heading.</summary>
    public string OpenPrsHeading => Labels.ProjectOpenPrsHeading;
#pragma warning restore CA1822, MA0041

    /// <summary>"5/12 items done" when the project's truth carries items; null otherwise.</summary>
    public string? ProgressText { get; private set => Set(ref field, value); }

    /// <summary>True when the issues count links to a Linear project filter or Linear URL.</summary>
    public bool CanOpenIssues { get; private set => Set(ref field, value); }

    /// <summary>True when the PRs count links to a PR review page or a repo's pull list.</summary>
    public bool CanOpenPrs { get; private set => Set(ref field, value); }

    /// <summary>The project's open PRs from truth, grouped by state and patched in place across refreshes.</summary>
    public ObservableCollection<ProjectSheetPrGroup> OpenPrGroups { get; } = [];

    /// <summary>Opens the issues list behind the sheet's issues count.</summary>
    internal Task OpenIssues(CancellationToken cancellationToken)
    {
        if (_one is not { } one || !CanOpenIssues)
        {
            return Task.CompletedTask;
        }

        if (ProjectCardView.LinearProjectId(one.Project.Id) is { } linearId)
        {
            IssuesRequested?.Invoke(this, new ProjectIssuesRequestedEventArgs(linearId, Heading));
            return Task.CompletedTask;
        }

        return LinearLink() is { } link ? link.Open(cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Opens the first PR the grouped list shows, else the first repo's pull list.</summary>
    internal Task OpenPrs(CancellationToken cancellationToken)
    {
        if (_one is null || !CanOpenPrs)
        {
            return Task.CompletedTask;
        }

        if (FirstOpenPr() is { } pr)
        {
            PrRequested?.Invoke(this, new ProjectPrRequestedEventArgs(pr.Repo, pr.Number));
            return Task.CompletedTask;
        }

        return Repos.FirstOrDefault(r => r.CanOpen) is { } repo ? repo.Open(cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Opens one open PR row on the Reviews page.</summary>
    internal void OpenPr(ProjectSheetPrItem pr)
    {
        ArgumentNullException.ThrowIfNull(pr);
        PrRequested?.Invoke(this, new ProjectPrRequestedEventArgs(pr.Repo, pr.Number));
    }

    private void DrawCounts(ProjectCardView card)
    {
        ProgressText = card.Truth is { TotalItems: > 0 } truth ? Labels.ProjectItemsDone(truth.DoneItems, truth.TotalItems) : null;
        SyncOpenPrs(card.Truth?.OpenPrs);
        if (card.Truth is { OpenPrs.Count: > 0 } listed)
        {
            // the count is of the list under it, drafts apart as on the row; the served count only reaches the PRs of Linear's issues
            PrsText = Labels.ProjectOpenPrs(listed.OpenPrs.Count(p => !string.Equals(p.State, "draft", StringComparison.Ordinal)));
        }

        CanOpenIssues = IssuesText is not null && !card.Counting && (ProjectCardView.LinearProjectId(card.Id) is not null || LinearLink() is not null);
        CanOpenPrs = PrsText is not null && (FirstOpenPr() is not null || Repos.Any(r => r.CanOpen));
    }

    private void ClearCounts()
    {
        (ProgressText, CanOpenIssues, CanOpenPrs) = (null, false, false);
        SyncOpenPrs(prs: null);
    }

    private ProjectSheetPrItem? FirstOpenPr() => OpenPrGroups.FirstOrDefault()?.Prs.FirstOrDefault();

    private ProjectLinkItem? LinearLink() =>
        Links.FirstOrDefault(l => l.CanOpen && string.Equals(l.Text, Labels.OpenIn("Linear"), StringComparison.Ordinal));

    private void SyncOpenPrs(IReadOnlyList<ProjectTruthPrView>? prs)
    {
        if (prs is not { Count: > 0 })
        {
            OpenPrGroups.Clear();
            _prGroups.Clear();
            _prItems.Clear();
            return;
        }

        HashSet<string> keptItems = new(StringComparer.Ordinal);
        HashSet<string> keptStates = new(StringComparer.Ordinal);
        List<string> states = [.. prs.Select(p => p.State).Distinct(StringComparer.Ordinal)];
        var ordered = ProjectRows.PrStateOrder.Where(s => states.Contains(s, StringComparer.Ordinal))
            .Concat(states.Where(s => !ProjectRows.PrStateOrder.Contains(s, StringComparer.Ordinal)));
        List<ProjectSheetPrGroup> groups = [];
        foreach (var state in ordered)
        {
            _ = keptStates.Add(state);
            var group = _prGroups.TryGetValue(state, out var existing) ? existing : _prGroups[state] = new ProjectSheetPrGroup(Labels.ProjectPrStateHeading(state));
            group.Show([.. prs.Where(p => string.Equals(p.State, state, StringComparison.Ordinal)).Select(p => KeepPrItem(p, keptItems))]);
            groups.Add(group);
        }

        Patch.To(OpenPrGroups, groups);
        Prune(_prGroups, keptStates);
        Prune(_prItems, keptItems);
    }

    private ProjectSheetPrItem KeepPrItem(ProjectTruthPrView pr, HashSet<string> kept)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"{pr.Repo}#{pr.Number}");
        _ = kept.Add(key);
        if (_prItems.TryGetValue(key, out var item))
        {
            item.Update(pr);
            return item;
        }

        return _prItems[key] = new ProjectSheetPrItem(pr);
    }

    private static void Prune<T>(Dictionary<string, T> cache, HashSet<string> kept)
    {
        List<string> goneKeys = [.. cache.Keys.Where(k => !kept.Contains(k))];
        foreach (var gone in goneKeys)
        {
            _ = cache.Remove(gone);
        }
    }
}
