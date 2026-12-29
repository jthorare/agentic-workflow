using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.ViewModels.Rows;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>
/// The Home page as rows (home spec §7.1, U1; issue 5250): the tabs with their counts, the filters, the line that names a source Sindri could not read, and the groups
/// of the selected split in the order the API ranked them. The filters run here, over the rows the page holds (it holds every page of the read), so a pick shows at once.
/// </summary>
internal sealed partial class HomeRowsViewModel : ObservableObject
{
    private readonly HomeRowFilter _repo = new(Labels.AllRepos, "repo", static r => Known(r.Row.Repo), static v => v);
    private readonly HomeRowFilter _project = new(Labels.HomeAllProjects, "project", static r => Known(r.Row.Decision?.Project), static v => v);
    private readonly HomeRowFilter _urgency = new(Labels.HomeAnyUrgency, "urgency", static r => r.Urgency, Labels.HomeUrgency, HomeRowItem.Urgencies);
    private readonly Dictionary<HomeSplit, HomeTab> _tabs = HomeSplits.InOrder.ToDictionary(static s => s, static s => new HomeTab(s));
    private readonly HomeRowGroup _needsYou = new(Labels.HomeNeedsYouGroup);
    private readonly HomeRowGroup _minion = new(Labels.HomeMinionGroup);
    private readonly HomeRowGroup _moving = new(Labels.HomeMovingGroup);
    private List<HomeRowItem> _open = [];
    private bool _lanesPending;

    /// <summary>Initializes a new instance of the <see cref="HomeRowsViewModel"/> class.</summary>
    public HomeRowsViewModel()
    {
        Filters = [_repo, _project, _urgency];
        ShowMoving(expanded: false);
        _moving.PropertyChanged += OnMovingChanged;
        foreach (var filter in Filters)
        {
            filter.Picked += (_, _) => Fill();
        }
    }

    /// <summary>The fact columns every row shows.</summary>
    public static IReadOnlyList<RowColumn> Columns { get; } = [new(HomeRowItem.Why, string.Empty), new(HomeRowItem.Object, string.Empty), new(HomeRowItem.From, string.Empty, Wide: true)];

    /// <summary>What a screen reader says for the tabs as a whole.</summary>
    public static string TabsName => Labels.HomeTabsName;

    /// <summary>What a screen reader says for the filters as a whole.</summary>
    public static string FiltersName => Labels.HomeFiltersName;

    /// <summary>The words of the button that turns every filter off.</summary>
    public static string ClearFiltersText => Labels.ClearFilters;

    /// <summary>The page's title.</summary>
    public static string Title => Labels.HomeTitle;

    /// <summary>The header's tabs, each with its open count; a filter does not change them.</summary>
    public ObservableCollection<HomeTab> Tabs { get; } = [];

    /// <summary>The filters: repo, project and urgency.</summary>
    public IReadOnlyList<HomeRowFilter> Filters { get; }

    /// <summary>True while at least one filter is offered.</summary>
    public bool HasFilters
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>True while a filter is on.</summary>
    public bool IsFiltered
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>"2 of 6 shown" while a filter is on and the tab has rows; null otherwise.</summary>
    public string? ShownLine
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The sources Sindri could not read in time, each with its last good read; null while every one is up to date.</summary>
    public string? SourceLine
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The groups that hold a row under the selected split and the filters.</summary>
    public ObservableCollection<HomeRowGroup> Groups { get; } = [];

    /// <summary>The one plain line a list with no rows shows, or null while it has rows.</summary>
    public string? EmptyLine
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The selected split.</summary>
    public HomeSplit Split
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>The row with the keyboard focus, as the page says it: a new order moves the other rows around it, so its control is not built again.</summary>
    internal HomeRowItem? Held { get; set; }

    /// <summary>Raised before the Minion tab leaves, so the page can hand keyboard focus off first.</summary>
    internal event EventHandler? MinionTabLeaving;

    /// <summary>Raised when `/` asks for the filters: the page focuses the first one.</summary>
    internal event EventHandler? FiltersFocusRequested;

    /// <summary>Raised when J or K is pressed outside the list: the page focuses its first row.</summary>
    internal event EventHandler? RowsFocusRequested;

    /// <summary>Raised before filters or Clear filters hide, carrying the filters that will stay offered so the page can hand keyboard focus off first.</summary>
    internal event EventHandler<HomeFiltersHidingEventArgs>? FiltersHiding;

    /// <summary>
    /// Whether the rows are behind with no event to say so: a limited row has no reset time and the lanes were not read yet, or a reset line says other words
    /// <paramref name="now"/> than the ones shown (the reset passed, or a new day began).
    /// </summary>
    internal bool IsResetBehind(DateTimeOffset now, TimeZoneInfo zone) =>
        _open.Exists(r => r.Row.ResetsAt is null
            ? _lanesPending && string.Equals(r.Row.Kind, "agent-limited", StringComparison.Ordinal)
            : !string.Equals(HomeRowItem.Of(r.Row, now, zone).SubLine, r.SubLine, StringComparison.Ordinal));

    /// <summary>Shows one read of Home in place of what the page held; the split and the filters stay. A row in two pages is listed once.</summary>
    /// <param name="pages">Every page of the read, in order.</param>
    /// <param name="now">The time the ages count to, in the owner's time zone.</param>
    /// <param name="zone">The owner's time zone for formatting historical last-read times across DST; null falls back to <paramref name="now"/>'s offset.</param>
    /// <param name="minion">Every page of the minion queue's read, in order, or null when there is none: those rows show only under the Minion tab.</param>
    internal void Show(IReadOnlyList<HomeView> pages, DateTimeOffset now, TimeZoneInfo? zone = null, IReadOnlyList<HomeView>? minion = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var waiting = Waiting();
        _open = Kept(pages.Concat(minion ?? []).SelectMany(static p => p.NeedsYou.Concat(p.Moving)).DistinctBy(static r => r.Id, StringComparer.Ordinal).Where(static r => string.Equals(r.State, "open", StringComparison.Ordinal)).Select(r => HomeRowItem.Of(r, now, zone)));
        SourceLine = Behind(pages.Count == 0 ? [] : pages[^1].Sources ?? [], now, zone);
        _lanesPending = LanesPending(pages);
        if (Filters.Any(f => f.IsOffered && !f.WouldOffer(_open)))
        {
            FiltersHiding?.Invoke(this, new HomeFiltersHidingEventArgs([.. Filters.Where(f => f.WouldOffer(_open))], clearing: false));
        }

        foreach (var filter in Filters)
        {
            filter.Offer(_open);
        }

        UnfoldNew(waiting);
        Fill();
    }

    private static bool LanesPending(IReadOnlyList<HomeView> pages) =>
        pages.Count > 0 && (pages[^1].Sources ?? []).Any(static s => string.Equals(s.Name, "home-lanes", StringComparison.Ordinal) && s.State is not ("ok" or "not-set-up"));

    /// <summary>Selects a split: its rows show, the counts and the filters stay. Another split unfolds the group of its first row.</summary>
    /// <param name="split">The split to show.</param>
    internal void Select(HomeSplit split)
    {
        if (split == Split)
        {
            return;
        }

        Split = split;
        Open();
        ShowMoving(_movingExpanded);
        Fill();
        UnfoldFirstMoving();
    }

    /// <summary>Turns every filter off (the Clear filters button, Esc).</summary>
    /// <returns>True when one was on.</returns>
    internal bool ClearFilters()
    {
        if (!IsFiltered)
        {
            return false;
        }

        FiltersHiding?.Invoke(this, new HomeFiltersHidingEventArgs([.. Filters.Where(f => f.WouldOffer(_open, clearing: true))], clearing: true));
        foreach (var filter in Filters)
        {
            filter.Reset();
            filter.Offer(_open);   // why: a value kept only because it was picked goes with the pick
        }

        Fill();
        return true;
    }

    /// <summary>Asks the page to focus the first filter.</summary>
    /// <returns>True when a filter is offered.</returns>
    internal bool FocusFilters()
    {
        if (HasFilters)
        {
            FiltersFocusRequested?.Invoke(this, EventArgs.Empty);
        }

        return HasFilters;
    }

    /// <summary>Asks the page to focus its first row.</summary>
    internal void FocusRows() => RowsFocusRequested?.Invoke(this, EventArgs.Empty);

    private static string? Known(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static string? Behind(IReadOnlyList<HomeSourceHealthView> sources, DateTimeOffset now, TimeZoneInfo? zone)
    {
        // A source that is not set up on this box has nothing to read. A state this app does not know counts as behind, so the page never claims more than was read.
        // Sources with the same reason share one entry: both aw-meta sources fail together, and after a start every source is not read yet.
        var behind = sources
            .Where(static s => s.State is not ("ok" or "not-set-up"))
            .GroupBy(ReasonOf, StringComparer.Ordinal)
            .Select(g => Labels.HomeSourcesFor(g.Select(s => Named(s, now, zone)).Distinct(StringComparer.Ordinal), g.Key))
            .ToList();
        return behind.Count == 0 ? null : Labels.HomeSourcesBehind(behind);
    }

    // Why a source could not be read, on one line, or empty. A stale source has only its time to tell: its served reason says the same in other words.
    private static string ReasonOf(HomeSourceHealthView source) =>
        source.Reason is null || string.Equals(source.State, "stale", StringComparison.Ordinal) ? string.Empty : string.Join(' ', source.Reason.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // A reason already says that the source was not read, so only a source without one says "(not read yet)".
    private static string Named(HomeSourceHealthView source, DateTimeOffset now, TimeZoneInfo? zone) =>
        source.LastGoodRead is null && ReasonOf(source).Length > 0 ? Labels.HomeSource(source.Name) : Labels.HomeSourceRead(source.Name, source.LastGoodRead, now, zone);

    private void Fill()
    {
        // why: the Minion tab shows only while it holds a row, so a box with no routine coordination looks as it did; a selected tab that emptied falls back to All
        if (Split == HomeSplit.Minion && !_open.Exists(static r => r.IsMinion))
        {
            Split = HomeSplit.All;
        }

        ShowTabs();
        var inTab = _open.Where(r => HomeSplits.Holds(Split, r)).ToList();
        var shown = inTab.Where(r => Filters.All(f => f.Passes(r))).ToList();
        ShowGroups(shown);
        HasFilters = Filters.Any(static f => f.IsOffered);
        IsFiltered = Filters.Any(static f => f.Value is not null);
        ShownLine = IsFiltered && inTab.Count > 0 ? Labels.HomeShownOf(shown.Count, inTab.Count) : null;
        EmptyLine = shown.Count > 0 ? null : EmptyLineOf(inTab.Count);
    }

    // Three empty lists that must not read alike: the filters hide every row, a source could not be read, and nothing is there.
    private string EmptyLineOf(int hidden)
    {
        if (hidden > 0)
        {
            return Labels.HomeNoMatch(hidden);
        }

        return SourceLine is not null && Split != HomeSplit.Messages ? Labels.HomeNothingRead : HomeSplits.EmptyLine(Split);   // why: the Messages line claims nothing about what was read
    }

    // A row that was on the page stays the same object and takes the new values.
    private List<HomeRowItem> Kept(IEnumerable<HomeRowItem> read)
    {
        var held = _open.ToDictionary(static r => r.Key, StringComparer.Ordinal);
        return [.. read.Select(fresh =>
        {
            if (!held.TryGetValue(fresh.Key, out var row))
            {
                return fresh;
            }

            row.Take(fresh);
            return row;
        })];
    }

    private void ShowTabs()
    {
        foreach (var (split, tab) in _tabs)
        {
            // why: All is New plus Needs you (spec §7.1), so no owner tab counts a Moving line; the Minion tab counts all it holds, or it could not be offered
            tab.Show(_open.Count(r => HomeSplits.Holds(split, r) && (split == HomeSplit.Minion || IsWaiting(r))), split == Split);
        }

        List<HomeTab> offered = [.. HomeSplits.InOrder.Select(s => _tabs[s]).Where(static t => t.Split != HomeSplit.Minion || t.Count > 0)];
        if (Tabs.Contains(_tabs[HomeSplit.Minion]) && !offered.Contains(_tabs[HomeSplit.Minion]))
        {
            MinionTabLeaving?.Invoke(this, EventArgs.Empty);
        }

        Patch.To(Tabs, offered);
    }

    // The rows first, so a group that comes in is filled. On a tab that holds rows, a group with no row is not listed.
    // An empty tab keeps the Needs you head with its 0 (#3733 frame tab-messages-empty): the tab's one line sits under it.
    private void ShowGroups(List<HomeRowItem> shown)
    {
        List<HomeRowItem> first = [.. shown.Where(static r => string.Equals(r.Row.Group, "needs-you", StringComparison.Ordinal))];
        Patch.To(_needsYou.Rows, Split == HomeSplit.Minion ? [] : first, Held);
        Patch.To(_minion.Rows, Split == HomeSplit.Minion ? first : [], Held);
        Patch.To(_moving.Rows, MovingLines([.. shown.Where(static r => string.Equals(r.Row.Group, "moving", StringComparison.Ordinal))]), Held);
        HomeRowGroup[] all = [_needsYou, _minion, _moving];
        Patch.To(Groups, shown.Count == 0 ? [_needsYou] : [.. all.Where(static g => g.Rows.Count > 0)]);
    }
}
