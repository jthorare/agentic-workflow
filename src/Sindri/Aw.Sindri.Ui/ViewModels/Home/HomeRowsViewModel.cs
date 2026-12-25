using System.ComponentModel;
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
    private List<HomeRowItem> _open = [];
    private HomeRowGroup? _emptyGroup;

    /// <summary>Initializes a new instance of the <see cref="HomeRowsViewModel"/> class.</summary>
    public HomeRowsViewModel()
    {
        Filters = [_repo, _project, _urgency];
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
    public IReadOnlyList<HomeTab> Tabs
    {
        get;
        private set => Set(ref field, value);
    } = [];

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
    public IReadOnlyList<HomeRowGroup> Groups
    {
        get;
        private set => Set(ref field, value);
    } = [];

    /// <summary>The one plain line a list with no rows shows, or null while it has rows.</summary>
    public string? EmptyLine
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>True while <see cref="EmptyLine"/> is shown under an unfolded empty group header.</summary>
    public bool IsEmptyLineShown => EmptyLine is not null && _emptyGroup?.IsCollapsed != true;

    /// <summary>The selected split.</summary>
    public HomeSplit Split
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Raised when `/` asks for the filters: the page focuses the first one.</summary>
    internal event EventHandler? FiltersFocusRequested;

    /// <summary>Raised when J or K is pressed outside the list: the page focuses its first row.</summary>
    internal event EventHandler? RowsFocusRequested;

    /// <summary>Raised before filters or Clear filters hide, carrying the filters that will stay offered so the page can hand keyboard focus off first.</summary>
    internal event EventHandler<HomeFiltersHidingEventArgs>? FiltersHiding;

    /// <summary>Shows one read of Home in place of what the page held; the split and the filters stay. A row in two pages is listed once.</summary>
    /// <param name="pages">Every page of the read, in order.</param>
    /// <param name="now">The time the ages count to, in the owner's time zone.</param>
    /// <param name="zone">The owner's time zone for formatting historical last-read times across DST; null falls back to <paramref name="now"/>'s offset.</param>
    /// <param name="minion">Every page of the minion queue's read, in order, or null when there is none: those rows show only under the Minion tab.</param>
    /// <param name="truncated">True when the owner's read stopped at the page cap with another cursor still open.</param>
    /// <param name="minionTruncated">The same for the minion queue's read.</param>
    /// <param name="keepMinion">True when the minion queue could not be read: its rows from the last read stay.</param>
    internal void Show(IReadOnlyList<HomeView> pages, DateTimeOffset now, TimeZoneInfo? zone = null, IReadOnlyList<HomeView>? minion = null, bool truncated = false, bool minionTruncated = false, bool keepMinion = false)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var kept = _open.Where(r => keepMinion && r.IsMinion).ToList();
        _open = [.. pages.Concat(minion ?? []).SelectMany(static p => p.NeedsYou.Concat(p.Moving)).DistinctBy(static r => r.Id, StringComparer.Ordinal).Where(static r => string.Equals(r.State, "open", StringComparison.Ordinal)).Select(r => HomeRowItem.Of(r, now)), .. kept];
        _ownerCut = truncated;
        _minionCut = keepMinion ? _minionCut : minionTruncated;
        MarkLoaded();
        SourceLine = Behind(pages.Count == 0 ? [] : pages[^1].Sources ?? [], now, zone);
        if (Filters.Any(f => f.IsOffered && !f.WouldOffer(_open)))
        {
            FiltersHiding?.Invoke(this, new HomeFiltersHidingEventArgs([.. Filters.Where(f => f.WouldOffer(_open))], clearing: false));
        }

        foreach (var filter in Filters)
        {
            filter.Offer(_open);
        }

        Fill();
    }

    /// <summary>Selects a split: its rows show, the counts and the filters stay.</summary>
    /// <param name="split">The split to show.</param>
    internal void Select(HomeSplit split)
    {
        Split = split;
        Fill();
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
        source.Reason is null || string.Equals(source.State, "stale", StringComparison.Ordinal) ? string.Empty : OneLine(source.Reason);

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

        Tabs = [.. HomeSplits.InOrder.Select(s => new HomeTab(s, HomeSplits.Label(s), _open.Count(r => HomeSplits.Holds(s, r)), s == Split)).Where(static t => t.Split != HomeSplit.Minion || t.Count > 0)];
        var inTab = _open.Where(r => HomeSplits.Holds(Split, r)).ToList();
        var shown = inTab.Where(r => Filters.All(f => f.Passes(r))).ToList();
        // An empty tab keeps the Needs you head with its 0 (#3733 frame tab-messages-empty): the tab's one line sits under it until the head folds.
        Groups = GroupsFor(shown);
        HasFilters = Filters.Any(static f => f.IsOffered);
        IsFiltered = Filters.Any(static f => f.Value is not null);
        ShownLine = IsFiltered && inTab.Count > 0 ? Labels.HomeShownOf(shown.Count, inTab.Count) : null;
        TruncatedLine = CutLine();
        EmptyLine = shown.Count > 0 ? null : EmptyLineOf(inTab.Count);
        OnChanged(nameof(IsEmptyLineShown));
    }

    private IReadOnlyList<HomeRowGroup> GroupsFor(List<HomeRowItem> shown)
    {
        if (shown.Count == 0)
        {
            var empty = new HomeRowGroup(Labels.HomeNeedsYouGroup, []);
            WatchEmptyGroup(empty);
            return [empty];
        }

        WatchEmptyGroup(group: null);
        return [.. new[] { Group(Split == HomeSplit.Minion ? Labels.HomeMinionGroup : Labels.HomeNeedsYouGroup, shown, "needs-you"), Group(Labels.HomeMovingGroup, shown, "moving") }.OfType<HomeRowGroup>()];
    }

    private void WatchEmptyGroup(HomeRowGroup? group)
    {
        if (_emptyGroup is { } old)
        {
            old.PropertyChanged -= OnEmptyGroupChanged;
        }

        _emptyGroup = group;
        if (_emptyGroup is not null)
        {
            _emptyGroup.PropertyChanged += OnEmptyGroupChanged;
        }
    }

    private void OnEmptyGroupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(HomeRowGroup.IsCollapsed), StringComparison.Ordinal))
        {
            OnChanged(nameof(IsEmptyLineShown));
        }
    }

    // Three empty lists that must not read alike: the filters hide every row, a source could not be read (or the read stopped at its cap), and nothing is there.
    private string EmptyLineOf(int hidden)
    {
        if (hidden > 0)
        {
            return Labels.HomeNoMatch(hidden);
        }

        return (SourceLine is not null || TruncatedLine is not null) && Split != HomeSplit.Messages ? Labels.HomeNothingRead : HomeSplits.EmptyLine(Split);   // why: the Messages line claims nothing about what was read
    }

    // On a tab that holds rows, a group with no row under the split is not listed.
    private static HomeRowGroup? Group(string heading, List<HomeRowItem> shown, string group)
    {
        var rows = shown.Where(r => string.Equals(r.Row.Group, group, StringComparison.Ordinal)).ToList();
        return rows.Count == 0 ? null : new HomeRowGroup(heading, rows);
    }
}
