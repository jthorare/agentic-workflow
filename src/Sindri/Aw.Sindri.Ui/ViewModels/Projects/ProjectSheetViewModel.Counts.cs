using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The sheet's linked issue/PR counts, progress line and grouped open PRs (<see cref="ProjectSheetViewModel"/>, continued; #2971).</summary>
internal sealed partial class ProjectSheetViewModel
{
    private const string LinearProjectPrefix = "linear:project/";

    private static readonly string[] _sheetPrOrder = ["ciRed", "waiting", "unknown", "ready", "draft"];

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

    /// <summary>The project's open PRs from truth, grouped by state.</summary>
    public IReadOnlyList<ProjectSheetPrGroup> OpenPrGroups { get; private set => Set(ref field, value); } = [];

    /// <summary>Opens the issues list behind the sheet's issues count.</summary>
    /// <param name="cancellationToken">Cancels a browser launch.</param>
    /// <returns>A task that finishes when the link has been opened.</returns>
    internal Task OpenIssues(CancellationToken cancellationToken)
    {
        if (_one is not { } one || !CanOpenIssues)
        {
            return Task.CompletedTask;
        }

        if (LinearProjectId(one.Project) is { } linearId)
        {
            IssuesRequested?.Invoke(this, new ProjectIssuesRequestedEventArgs(linearId, Heading));
            return Task.CompletedTask;
        }

        return LinearLink() is { } link ? link.Open(cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Opens the PR list or first open PR behind the sheet's PRs count.</summary>
    /// <param name="cancellationToken">Cancels a browser launch.</param>
    /// <returns>A task that finishes when the link has been opened.</returns>
    internal Task OpenPrs(CancellationToken cancellationToken)
    {
        if (_one is not { } one || !CanOpenPrs)
        {
            return Task.CompletedTask;
        }

        if (PreferredPr(one.Project.Truth?.OpenPrs) is { } pr)
        {
            PrRequested?.Invoke(this, new ProjectPrRequestedEventArgs(pr.Repo, pr.Number));
            return Task.CompletedTask;
        }

        return Repos.FirstOrDefault(r => r.CanOpen) is { } repo ? repo.Open(cancellationToken) : Task.CompletedTask;
    }

    /// <summary>Opens one open PR row on the Reviews page.</summary>
    /// <param name="pr">The PR row.</param>
    internal void OpenPr(ProjectSheetPrItem pr)
    {
        ArgumentNullException.ThrowIfNull(pr);
        PrRequested?.Invoke(this, new ProjectPrRequestedEventArgs(pr.Repo, pr.Number));
    }

    private void DrawCounts(ProjectCardView card)
    {
        ProgressText = card.Truth is { TotalItems: > 0 } truth ? Labels.ProjectItemsDone(truth.DoneItems, truth.TotalItems) : null;
        OpenPrGroups = BuildPrGroups(card.Truth?.OpenPrs);
        CanOpenIssues = IssuesText is not null && !card.Counting && (LinearProjectId(card) is not null || LinearLink() is not null);
        CanOpenPrs = PrsText is not null && (PreferredPr(card.Truth?.OpenPrs) is not null || Repos.Any(r => r.CanOpen));
    }

    private void ClearCounts()
    {
        ProgressText = null;
        CanOpenIssues = false;
        CanOpenPrs = false;
        OpenPrGroups = [];
    }

    private static string? LinearProjectId(ProjectCardView card) =>
        card.Id.StartsWith(LinearProjectPrefix, StringComparison.Ordinal) && card.Id.Length > LinearProjectPrefix.Length
            ? card.Id[LinearProjectPrefix.Length..]
            : null;

    private ProjectLinkItem? LinearLink() =>
        Links.FirstOrDefault(l => l.CanOpen && string.Equals(l.Text, Labels.OpenIn("Linear"), StringComparison.Ordinal));

    private static ProjectTruthPrView? PreferredPr(IReadOnlyList<ProjectTruthPrView>? prs) =>
        prs is not { Count: > 0 } ? null : prs.FirstOrDefault(p => string.Equals(p.State, "ciRed", StringComparison.Ordinal)) ?? prs[0];

    private static List<ProjectSheetPrGroup> BuildPrGroups(IReadOnlyList<ProjectTruthPrView>? prs)
    {
        if (prs is not { Count: > 0 })
        {
            return [];
        }

        List<string> states = [.. prs.Select(p => p.State).Distinct(StringComparer.Ordinal)];
        var ordered = _sheetPrOrder.Where(s => states.Contains(s, StringComparer.Ordinal))
            .Concat(states.Where(s => !_sheetPrOrder.Contains(s, StringComparer.Ordinal)));
        return [.. ordered.Select(state => new ProjectSheetPrGroup(
            state,
            Labels.ProjectPrStateHeading(state),
            [.. prs.Where(p => string.Equals(p.State, state, StringComparison.Ordinal)).Select(p => new ProjectSheetPrItem(p))]))];
    }
}
