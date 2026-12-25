namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The Agents page's width, no-match and empty actions (<see cref="AgentsPageViewModel"/>, continued; agents spec §2, §3).</summary>
internal sealed partial class AgentsPageViewModel
{
    /// <summary>True under the page width where only Status, Agent and For stay.</summary>
    public bool IsCompact { get; private set => Set(ref field, value); }

    /// <summary>True when every column shows.</summary>
    public bool IsWide => !IsCompact;

    /// <summary>True while the list is the narrow column beside an open terminal: a row is its glyph, its name and its status word (#6566).</summary>
    public bool IsNarrow { get; private set => Set(ref field, value); }

    /// <summary>True when the Repository column shows: the page is wide and some row has a repository.</summary>
    public bool ShowsRepo { get; private set => Set(ref field, value); }

    /// <summary>True when the Where it runs column shows: the page is wide and some row says where it runs.</summary>
    public bool ShowsWhere { get; private set => Set(ref field, value); }

    /// <summary>True when the What it is doing column shows: the page is wide and some row asks or runs a Step.</summary>
    public bool ShowsDoing { get; private set => Set(ref field, value); }

    /// <summary>"Clear filters": the button on the no-match line.</summary>
    public string ClearFiltersText { get; } = Labels.ClearFilters;

    /// <summary>True while a filter is set.</summary>
    public bool IsFiltered => ProviderFilter is not null || StateFilter is not null || RepoFilter is not null || !string.IsNullOrWhiteSpace(SearchText);

    /// <summary>True when the list has sessions and the filters leave none of them: the line offers to clear the filters.</summary>
    public bool ShowsClearFilters => IsEmpty && IsFiltered && _list is { Sessions.Count: > 0 };

    /// <summary>What resumes a recently ended session, for its sheet.</summary>
    /// <param name="reference">The session's ref.</param>
    /// <returns>Null when the ref is not a recently ended session; empty when it has no resume command; else the command.</returns>
    internal string? ResumeOf(string reference) => _ended.TryGetValue(reference, out var ended) ? ended.ResumeCommand : null;

    /// <summary>The list's width changed: under 640 px the table keeps three columns, and under 480 px (beside a terminal) a row keeps its glyph, name and status word.</summary>
    /// <param name="width">The list's width in px.</param>
    internal void Resize(double width)
    {
        var (compact, narrow) = (width < Labels.AgentsWideFrom, width < Labels.AgentsNarrowUnder);
        if (compact == IsCompact && narrow == IsNarrow)
        {
            return;
        }

        (IsCompact, IsNarrow) = (compact, narrow);
        OnChanged(nameof(IsWide));
        OnChanged(nameof(HasColumns));
        foreach (var row in _rows.Values)
        {
            row.SetCompact(compact, narrow);
        }

        foreach (var ended in _ended.Values)
        {
            ended.IsNarrow = narrow;
        }

        RefreshColumns(_columnRows);   // the rows the table shows, not every row: a filter that leaves only no-repo rows must keep Repository dropped
    }

    // The rows the columns were last worked out from (the filtered ones), so a resize decides over the same rows.
    private List<SessionRowViewModel> _columnRows = [];

    // An optional column shows while the page is wide and some row has a value for it; the header and every row follow, so the head never sits over an empty column.
    private void RefreshColumns(IEnumerable<SessionRowViewModel> rows)
    {
        var shown = rows.ToList();
        _columnRows = shown;
        (ShowsRepo, ShowsWhere, ShowsDoing) = (IsWide && shown.Exists(static r => r.HasRepoValue), IsWide && shown.Exists(static r => r.HasWhereValue), IsWide && shown.Exists(static r => r.HasDoingValue));
        foreach (var row in _rows.Values)
        {
            row.SetColumns(ShowsRepo, ShowsWhere, ShowsDoing);
        }
    }

    /// <summary>Drops every filter and draws the list again.</summary>
    internal void ClearFilters()
    {
        (ProviderFilter, StateFilter, RepoFilter) = (null, null, null);
        SearchText = string.Empty;
        OnChanged(nameof(ProviderFilterName));
        OnChanged(nameof(StateFilterName));
        OnChanged(nameof(RepoFilterName));
        Redraw();
    }
}
