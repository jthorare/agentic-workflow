using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>
/// An opened concept's member list (<see cref="WholeMapViewModel"/>, continued; #3674): tabs with the counts the card shows, and the ranked list, 50 a page, through the same list the area stage uses.
/// A fifth tab, Pages (#4274), is the app's own: it asks the server for no list, it shows the concept's Pages and actions section in the list's place (#4651).
/// </summary>
internal sealed partial class WholeMapViewModel
{
    private const string PagesTabKey = "pages";

    private static readonly string[] _tabKeys = ["all", "code", "feature", "record"];

    private bool _pagesTab;

    /// <summary>Raised when the Pages tab's section wants the concept's pages read: on the tab's click, and when the list was read again under it.</summary>
    internal event EventHandler? ConceptPagesRequested;

    /// <summary>Gets a value indicating whether the Pages tab is the chosen one on a concept's list.</summary>
    internal bool IsPagesTab => _pagesTab && IsConceptList;

    /// <summary>
    /// Gets a value indicating whether the list's body shows under the tab row: the rows, the skeleton, the pager, the empty line and the failure line (#4651).
    /// False while the Pages tab is chosen: its section takes the list's place, so no row of the list stays on screen or live under it.
    /// </summary>
    public bool ShowListBody => !IsPagesTab && !IsMapTab;

    /// <summary>Raised when another tab or page of the concept's list is wanted (the tab and the page, 1-based).</summary>
    internal event EventHandler<ValueEventArgs<(string Tab, int Page)>>? ConceptListRequested;

    /// <summary>The tab of the concept's list on screen: all, code, feature or record.</summary>
    internal string ConceptTab { get; private set; } = "all";

    /// <summary>The page of the concept's list on screen (1-based).</summary>
    internal int ConceptPage { get; private set; } = 1;

    /// <summary>Gets whether the answer on the stage is a concept's member list.</summary>
    public bool IsConceptList => HasConcept && Answer?.ConceptList is not null;

    /// <summary>Gets the accessible name of the row of tabs.</summary>
    public static string ConceptTabsName => Labels.ContextWholeConceptTabs;

    /// <summary>Gets the line for a concept that holds nothing.</summary>
    public static string ConceptEmptyText => Labels.ContextWholeConceptEmpty;

    /// <summary>Gets whether the empty concept's line shows.</summary>
    public bool ShowConceptEmpty => Answer?.ConceptList is { } list && HasConcept && TotalOf(list) == 0;

    /// <summary>Gets the tabs, All first, each with the count it holds, Pages and Map last; empty when the stage is not a concept's list.</summary>
    public IReadOnlyList<ConceptTabItem> ConceptTabs => HasConcept && Answer is { ConceptList: { } list } answer
        ? [.. _tabKeys.Select(key => TabOf(key, list)), PagesTabOf(answer.Pages?.Count ?? 0), MapTabOf(list)]
        : [];

    // The card's count: the code its features are implemented by, the features and the records.
    private static int TotalOf(WholeConceptList list) => list.Code + list.Features + list.Records;

    // A tab of the list: the one the list is of reads selected, unless the Pages tab is chosen over it.
    private ConceptTabItem TabOf(string key, WholeConceptList list)
    {
        var count = key switch { "code" => list.Code, "feature" => list.Features, "record" => list.Records, _ => TotalOf(list) };
        return new ConceptTabItem(key, Labels.ContextWholeConceptTab(key, count), !_pagesTab && !_mapTab && string.Equals(key, list.Tab, StringComparison.Ordinal), CanChoose: count > 0);
    }

    // The Pages tab: the count of the concept's pages the list answer names; a concept with no page has nothing to choose.
    private ConceptTabItem PagesTabOf(int count) => new(PagesTabKey, Labels.ContextWholeConceptTab(PagesTabKey, count), _pagesTab, CanChoose: count > 0);

    /// <summary>
    /// A tab was pressed: the list of that tab, from its first page. A tab that holds nothing, or the list tab asked for last, asks for nothing.
    /// The list tab asked for last is the tab of the list being read while a read runs, else the tab of the list on screen (#4641): a press on the tab on screen while
    /// another tab's list is read asks for its list again, so the older read's answer is dropped; a press on the tab whose own tab change or page turn is read asks for nothing.
    /// Pages asks for no list: its section shows over the list on screen and the concept's pages are read; the list's own tab pressed after it only hides the section again.
    /// The press alone turns the Pages tab on or off (#4641): a list tab hides the section at once, before its list answers, and a list answer that lands later never does.
    /// </summary>
    /// <param name="key">all, code, feature, record or pages.</param>
    internal void ChooseTab(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (ConceptTabs.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.Ordinal)) is not { CanChoose: true } tab)
        {
            return;
        }

        if (ChooseSpecialTab(key, tab.IsSelected))
        {
            return;
        }

        var askedLast = string.Equals(key, ListLoading && _tabReading is { } reading ? reading : ConceptTab, StringComparison.Ordinal);   // the list on screen, or the one being read that replaces it: nothing more to ask for
        SetPagesTab(on: false);
        SetMapTab(on: false);
        if (!askedLast)
        {
            ConceptListRequested?.Invoke(this, new ValueEventArgs<(string, int)>((key, 1)));
        }
    }

    // The Map and Pages tabs ask for no list: each turns its own section on and reads its own data. True when the key was one of them.
    private bool ChooseSpecialTab(string key, bool isSelected)
    {
        if (string.Equals(key, MapTabKey, StringComparison.Ordinal))
        {
            if (!isSelected)
            {
                SetPagesTab(on: false);
                SetMapTab(on: true);
                ReadMap();
            }

            return true;
        }

        if (string.Equals(key, PagesTabKey, StringComparison.Ordinal))
        {
            if (!isSelected)
            {
                SetMapTab(on: false);
                SetPagesTab(on: true);
                ConceptPagesRequested?.Invoke(this, EventArgs.Empty);
            }

            return true;
        }

        return false;
    }

    private void SetPagesTab(bool on)
    {
        if (_pagesTab != on)
        {
            _pagesTab = on;
            OnChanged(nameof(ConceptTabs));
            OnChanged(nameof(ShowPages));
            OnChanged(nameof(ShowListBody));
        }
    }

    // A concept's member list on the stage: the list from the answer, no canvas and no edges.
    private void ShowConceptList(WholeMapView answer, WholeConceptList list)
    {
        (_overview, _beforeZoom, IsAreaOpen, AreaTitle) = (null, null, false, string.Empty);
        (HitKeys, IsZoomed, MoreTouchedText, _zoomSet) = (new HashSet<string>(StringComparer.Ordinal), false, string.Empty, null);
        (SearchActive, NoMatches, _searchSet) = (false, false, null);
        _layoutRun++;   // a layout still running is for an area that is gone
        Answer = answer;
        (ListLoading, IsListFailed) = (false, false);
        Geometry = null;
        var underPages = _pagesTab;   // a list answer never turns the Pages tab off, a press of a list tab does (ChooseTab): a page turn, a newer map or an older tab's late answer lands under the section
        (_pagesTab, ConceptTab, ConceptPage) = (underPages, list.Tab, list.Page);
        (AreaKey, AreaPage, AreaPages, AreaLaidOut) = (string.Empty, list.Page, list.Pages, Task.CompletedTask);
        ByAreaNote = string.Empty;
        ForgetHighlight();
        Head = Labels.ContextWholeHead(answer.MapVersion);
        _size = (answer.Counts.Nodes, answer.Counts.Edges, TimeZoneInfo.ConvertTime(answer.AsOf, _zone()));
        Areas = [];
        (IsReady, IsLoading, IsFailed) = (true, false, false);
        if (!underPages)
        {
            PagesFollow(answer);
        }

        FitFromScratch();
        Changed();
        if (MapNeedsRead(answer.MapVersion))
        {
            ReadMap();   // a newer map under the Map tab: the cut map is read again, the list answer is kept
        }

        if (underPages && (Pages.IsLoading || Pages.IsFailed))
        {
            ConceptPagesRequested?.Invoke(this, EventArgs.Empty);   // the whole read ran under the section (its loading or failure line shows): the pages are read again; a page turn keeps them
        }
    }
}
