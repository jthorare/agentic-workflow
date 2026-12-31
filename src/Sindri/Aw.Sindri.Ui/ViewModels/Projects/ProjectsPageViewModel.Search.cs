using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>
/// The Projects page's search (<see cref="ProjectsPageViewModel"/>, continued; issue 3717 frames round 13 search, search-none): `/` puts focus in the field,
/// the rows of the view shown keep only projects whose name, note or lead holds the words (any case), the field counts "2 of 32", a row found only by its
/// note says so, and Esc clears it. It filters what the server served; it reads nothing.
/// </summary>
internal sealed partial class ProjectsPageViewModel
{
    private const int PastedKeyLength = 8;

    private bool _searchFocused;
    private string? _selectedBeforeSearch;

    /// <summary>True while a shell detail sheet is open over the page (#2965): empty Esc is left to the shell to close it.</summary>
    internal bool IsSheetOpen { get; set; }

    /// <summary>`/` asked for the search field: the view focuses it.</summary>
    internal event EventHandler? SearchRequested;

    /// <summary>What is typed in the search field. Public set: the field writes it back (TwoWay).</summary>
    public string SearchText
    {
        get;
        set
        {
            var wasSearching = IsSearching;
            var text = value ?? string.Empty;
            if (string.Equals(field, text, StringComparison.Ordinal))
            {
                return;
            }

            if (!wasSearching && text.Trim().Length > 0)
            {
                _selectedBeforeSearch = SelectedId;
            }

            Set(ref field, text);
            OnChanged(nameof(IsSearching));
            Arrange();
            if (wasSearching && !IsSearching)
            {
                RestoreSelectedBeforeSearch();
            }
        }
    } = string.Empty;

    /// <summary>True while the field holds words.</summary>
    public bool IsSearching => Query.Length > 0;

    /// <summary>"2 of 32": the rows found of the rows the view holds; empty while not searching.</summary>
    public string SearchCount { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the search found no project in the view: its own empty state.</summary>
    public bool IsSearchEmpty { get; private set => Set(ref field, value); }

    /// <summary>"No project matches “xyz”".</summary>
    public string SearchEmptyTitle { get; private set => Set(ref field, value); } = string.Empty;

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The field's placeholder.</summary>
    public string SearchPlaceholder => ShowsBarLabels ? Labels.ProjectsSearchPlaceholder : Labels.ProjectsSearchPlaceholderShort;

    /// <summary>The field's accessible name.</summary>
    public string SearchName => Labels.ProjectsSearchName;

    /// <summary>What search looks at, under the no-match title.</summary>
    public string SearchEmptyBody => Labels.ProjectsSearchNoneBody;

    /// <summary>The no-match state's button.</summary>
    public string ClearSearchText => Labels.ProjectsClearSearch;

    /// <summary>The key on the no-match button.</summary>
    public string ClearSearchKey => Labels.ProjectsClearSearchKey;
#pragma warning restore CA1822, MA0041

    private string Query => SearchText.Trim();

    /// <summary>Esc in the field, or Clear search: empties the field.</summary>
    /// <returns>True when there was text to clear.</returns>
    internal bool ClearSearch()
    {
        if (SearchText.Length == 0)
        {
            return false;
        }

        SearchText = string.Empty;
        return true;
    }

    /// <summary>Down from the search box: selects and focuses the first matching row (#2965).</summary>
    internal bool FocusFirstMatch()
    {
        if (Walk() is not { Count: > 0 } ids)
        {
            return false;
        }

        (_selectedBeforeSearch, SelectedId) = (null, ids[0]);
        MarkSelected();
        FocusRequested?.Invoke(this, new ProjectFocusEventArgs(ProjectFocus.Card, ids[0]));
        return true;
    }

    /// <summary>Esc on an empty search box: returns focus to the selected row on the active Projects list when no sheet is open (#2965).</summary>
    internal bool LeaveSearch()
    {
        if (!IsActive || IsSheetOpen || IsTriageView || Walk() is not { Count: > 0 } ids)
        {
            return false;
        }

        var target = SelectedId is { } selected && ids.Contains(selected, StringComparer.Ordinal) ? selected : ids[0];
        FocusRequested?.Invoke(this, new ProjectFocusEventArgs(ProjectFocus.Card, target));
        return true;
    }

    private void RestoreSelectedBeforeSearch()
    {
        var before = _selectedBeforeSearch;
        _selectedBeforeSearch = null;
        if (before is not null && Walk().Contains(before, StringComparer.Ordinal))
        {
            SelectedId = before;
            MarkSelected();
        }
    }

    /// <summary>The field got or lost focus: the footer shows the field's keys (Esc clear, ↓ to the list, Enter open) while it has it.</summary>
    /// <param name="focused">True while the field has focus.</param>
    internal void SearchFocused(bool focused)
    {
        _searchFocused = focused;
        ShowKeyHints();
    }

    private bool AskedForSearch()
    {
        SearchRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // The projects the search keeps: all while the field is empty.
    private IReadOnlyList<ProjectCardView> Searched(IReadOnlyList<ProjectCardView> cards) =>
        IsSearching ? [.. cards.Where(MatchesSearch)] : cards;

    private bool MatchesSearch(ProjectCardView card) =>
        ByName(card) || ByLead(card) || ByState(card) || ByKey(card) || ByNote(card);

    private bool ByName(ProjectCardView card) => card.Name.Contains(Query, StringComparison.OrdinalIgnoreCase);

    private bool ByLead(ProjectCardView card) => card.Lead?.Name?.Contains(Query, StringComparison.OrdinalIgnoreCase) == true;

    private bool ByState(ProjectCardView card) =>
        Labels.ProjectStateWord(card.State).Contains(Query, StringComparison.OrdinalIgnoreCase)
        || (card.State?.Contains(Query, StringComparison.OrdinalIgnoreCase) == true);

    // The row doesn't show the id, so a few letters of it must not count: only as much as a person would paste.
    private bool ByKey(ProjectCardView card) =>
        Query.Length >= PastedKeyLength && ProjectCardView.LinearProjectId(card.Id) is { } key && key.Contains(Query, StringComparison.OrdinalIgnoreCase);

    private bool ByNote(ProjectCardView card) => card.Notes?.Contains(Query, StringComparison.OrdinalIgnoreCase) == true;

    // After a layout: the field's count, the no-match state, and the rows found only by their note.
    private void ShowSearch(IEnumerable<ProjectCardView> inScope, int total, int found)
    {
        SearchCount = IsSearching ? Labels.ProjectsSearchCount(found, total) : string.Empty;
        IsSearchEmpty = IsSearching && found == 0 && (!IsTriageView || total > 0);
        SearchEmptyTitle = IsSearchEmpty ? Labels.ProjectsSearchNone(Query) : string.Empty;
        MarkNoteMatches(inScope);
    }

    private void MarkNoteMatches(IEnumerable<ProjectCardView> inScope)
    {
        foreach (var served in inScope)
        {
            if (_cards.TryGetValue(served.Id, out var card))
            {
                card.MatchedInNote = IsSearching && !ByName(served) && !ByLead(served) && !ByState(served) && !ByKey(served) && ByNote(served);
            }
        }
    }
}
