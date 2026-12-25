namespace Aw.Sindri.Ui.Platform;

/// <summary>
/// The app's local preferences (UI spec §12.3): presentation only, never logic. Read values are clamped
/// (<see cref="Clamp"/>); a file that is malformed or of another <see cref="Version"/> reads as <see cref="Defaults"/>
/// (<see cref="Api.PreferencesJson"/>).
/// </summary>
/// <param name="Version">The file format; <see cref="CurrentVersion"/>.</param>
/// <param name="Window">The main window's bounds, or null to let the platform place it.</param>
/// <param name="SheetWidth">The detail sheet's width (<see cref="MinSheetWidth"/>–<see cref="MaxSheetWidth"/>).</param>
/// <param name="LastPage">The page open at exit: Home, Queue, Decisions, Services, Health or Settings.</param>
/// <param name="SeenIds">Needs-you row ids already seen (§5), newest last, at most <see cref="MaxSeenIds"/>.</param>
/// <param name="PaletteHistory">Command-palette entries run, newest last, at most <see cref="MaxPaletteHistory"/>.</param>
/// <param name="TextScale">The type ramp's scale (<see cref="MinTextScale"/>–<see cref="MaxTextScale"/>).</param>
/// <param name="ReduceMotion">The in-app Reduce motion switch: forces the reduced path whatever the OS says.</param>
/// <param name="SeenPages">Per concept ("&lt;repo&gt;/&lt;concept id&gt;"), the suggested page keys already seen (pages spec §3.5), at most <see cref="MaxSeenConcepts"/> concepts of <see cref="MaxSeenPagesPerConcept"/> keys.</param>
/// <param name="WorkView">The Work page's last pick on the Sindri / Linear switch: <see cref="SindriView"/> or <see cref="LinearView"/> (Linear hub spec §3).</param>
/// <param name="LinearSince">The marker the since-you-looked strip last dismissed; null before the first Dismiss (Linear hub spec §3).</param>
/// <param name="HomeLayout">What Home shows: <see cref="HomePanels"/> or <see cref="HomeRows"/> (home spec §7.1, U1).</param>
/// <param name="LinearUpdatesCollapsed">True when the Work page's Linear updates panel is folded to its header (#5256).</param>
/// <param name="BoardHubEnabled">The Work page's Board | List switcher (boards spec PR 4). False is the rollback: Work shows the list only, and G B does nothing.</param>
/// <param name="WorkLayout">The Work page's last pick on the Board | List | Wall switcher: <see cref="ListLayout"/>, <see cref="BoardLayout"/>, or <see cref="WallLayout"/>.</param>
/// <param name="WallViewEnabled">The Work page's Wall segment (boards spec PR 12). False is the rollback: hides Wall and disables G L.</param>
/// <param name="WallDisplayMode">The Live Wall layout mode: <see cref="WallModeGrid"/> or <see cref="WallModeColumns"/>.</param>
/// <param name="ReviewsBoard">The Reviews sidebar entry last picked: <see cref="ReviewsNeeds"/> (Needs My Review) or <see cref="ReviewsMine"/> (My PRs).</param>
/// <param name="ReviewsRepoOrder">The repos of the Reviews queue in the order the viewer dragged them to (owner/name, first wins); repos not listed follow A to Z. Null reads as no order.</param>
/// <param name="ReviewsFoldedRepos">The repo headings the viewer folded, one entry per board and repo ("needs|owner/name"). Null reads as none.</param>
/// <param name="ReviewsHiddenRepos">The repos the viewer hid from the Reviews queue (owner/name). Null reads as none.</param>
/// <param name="ReviewsViewed">Per PR ("owner/name#N"), the files the viewer marked Viewed: path to the fingerprint of the file's diff when it was marked (#5525 R2). A file whose diff changed since reads as not viewed. At most <see cref="MaxViewedPulls"/> PRs of <see cref="MaxViewedFiles"/> files, the newest last. Null reads as none.</param>
/// <param name="ReviewsChat">The review chat pane's width and the custom buttons of the review bar (#5525 R3). Null reads as the defaults.</param>
/// <param name="ReviewsDrafts">Per PR ("owner/name#N"), the review not sent yet (issue 3099). Null reads as none.</param>
/// <param name="ReviewsSeenHeads">Per PR ("owner/name#N"), the head commit the viewer last opened (#5525 R2): a PR whose head differs is flagged updated. At most <see cref="MaxSeenHeads"/>, the newest last. Null reads as none.</param>
internal sealed record UiPreferences(
    int Version,
    WindowBounds? Window,
    double SheetWidth,
    string LastPage,
    IReadOnlyList<string> SeenIds,
    IReadOnlyList<string> PaletteHistory,
    double TextScale,
    bool ReduceMotion,
    IReadOnlyDictionary<string, IReadOnlyList<string>> SeenPages,
    string WorkView = UiPreferences.SindriView,
    string? LinearSince = null,
    string HomeLayout = UiPreferences.HomePanels,
    bool LinearUpdatesCollapsed = false,
    bool BoardHubEnabled = true,
    string WorkLayout = UiPreferences.ListLayout,
    bool WallViewEnabled = true,
    string WallDisplayMode = UiPreferences.WallModeGrid,
    string ReviewsBoard = UiPreferences.ReviewsNeeds,
    IReadOnlyList<string>? ReviewsRepoOrder = null,
    IReadOnlyList<string>? ReviewsFoldedRepos = null,
    IReadOnlyList<string>? ReviewsHiddenRepos = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? ReviewsViewed = null,
    IReadOnlyDictionary<string, string>? ReviewsSeenHeads = null,
    ReviewChatPrefs? ReviewsChat = null,
    IReadOnlyDictionary<string, ReviewDraftPrefs>? ReviewsDrafts = null)
{
    /// <summary>The most PRs whose Viewed files are kept (the oldest go first).</summary>
    internal const int MaxViewedPulls = 200;

    /// <summary>The most Viewed files kept per PR; GitHub lists 3,000 files at most.</summary>
    internal const int MaxViewedFiles = 3000;

    /// <summary>The most opened heads kept (the oldest go first).</summary>
    internal const int MaxSeenHeads = 1000;

    /// <summary>The Reviews sidebar's Needs My Review entry: the first run's pick.</summary>
    internal const string ReviewsNeeds = "needs";

    /// <summary>The Reviews sidebar's My PRs entry.</summary>
    internal const string ReviewsMine = "mine";

    /// <summary>The most repos each Reviews list keeps (the first entries stay).</summary>
    internal const int MaxReviewRepos = 500;

    /// <summary>Work as its list: the layout a first run shows.</summary>
    internal const string ListLayout = "list";

    /// <summary>Work as the board.</summary>
    internal const string BoardLayout = "board";

    /// <summary>Work as the multi-pane live Rex/tmux wall (boards spec PR 12).</summary>
    internal const string WallLayout = "wall";

    /// <summary>Wall tiled in a responsive 2-row grid (2x2 narrow, 3x2 wide, 4x2 ultrawide).</summary>
    internal const string WallModeGrid = "grid";

    /// <summary>Wall arranged as full-height side-by-side horizontal columns.</summary>
    internal const string WallModeColumns = "columns";

    /// <summary>Home as its panels: the layout a first run shows.</summary>
    internal const string HomePanels = "panels";

    /// <summary>Home as one ranked list of rows.</summary>
    internal const string HomeRows = "rows";

    /// <summary>The Work page's own view: the queue.</summary>
    internal const string SindriView = "Sindri";

    /// <summary>The Work page's Linear view.</summary>
    internal const string LinearView = "Linear";

    /// <summary>The format this build writes and reads.</summary>
    internal const int CurrentVersion = 1;

    /// <summary>The window's minimum width (§3.2).</summary>
    internal const double MinWidth = 1000;

    /// <summary>The window's minimum height (§3.2).</summary>
    internal const double MinHeight = 600;

    /// <summary>The detail sheet's default width (§3.2).</summary>
    internal const double DefaultSheetWidth = 520;

    /// <summary>The detail sheet's narrowest width.</summary>
    internal const double MinSheetWidth = 420;

    /// <summary>The detail sheet's widest width.</summary>
    internal const double MaxSheetWidth = 760;

    /// <summary>The smallest text scale (§14.2).</summary>
    internal const double MinTextScale = 0.9;

    /// <summary>The largest text scale.</summary>
    internal const double MaxTextScale = 1.3;

    /// <summary>The most seen ids kept (the oldest go first).</summary>
    internal const int MaxSeenIds = 5000;

    /// <summary>The most concepts whose seen suggested pages are kept (the oldest go first).</summary>
    internal const int MaxSeenConcepts = 2000;

    /// <summary>The most seen suggested page keys kept per concept (the oldest go first).</summary>
    internal const int MaxSeenPagesPerConcept = 200;

    /// <summary>The most palette entries kept (the oldest go first).</summary>
    internal const int MaxPaletteHistory = 20;

    /// <summary>The page the app opens on with no preference.</summary>
    internal const string DefaultPage = "Home";

    /// <summary>The pages <see cref="LastPage"/> may name.</summary>
    internal static IReadOnlyList<string> Pages { get; } = ["Home", "Work", "Context", "Agents", "System", "Settings"];

    /// <summary>The preferences of a first run.</summary>
    internal static UiPreferences Defaults { get; } = new(CurrentVersion, Window: null, DefaultSheetWidth, DefaultPage, [], [], TextScale: 1.0, ReduceMotion: false, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal));

    /// <summary>
    /// These preferences within their limits: bounds below the window minimum grow to it (bounds that aren't finite are
    /// dropped), the sheet width and text scale are clamped (not finite: their defaults), an unknown page reads as
    /// <see cref="DefaultPage"/>, blank and repeated ids are dropped and the lists keep their newest entries.
    /// </summary>
    /// <returns>The clamped preferences.</returns>
    internal UiPreferences Clamp() => new(
        CurrentVersion,
        ClampWindow(Window),
        double.IsFinite(SheetWidth) ? Math.Clamp(SheetWidth, MinSheetWidth, MaxSheetWidth) : DefaultSheetWidth,
        Pages.Contains(LastPage, StringComparer.Ordinal) ? LastPage : DefaultPage,
        Newest(SeenIds, MaxSeenIds),
        Newest(PaletteHistory, MaxPaletteHistory),
        double.IsFinite(TextScale) ? Math.Clamp(TextScale, MinTextScale, MaxTextScale) : Defaults.TextScale,
        ReduceMotion,
        ClampSeenPages(SeenPages),
        ClampView(WorkView),
        NonBlank(LinearSince),
        ClampHome(HomeLayout),
        LinearUpdatesCollapsed,
        BoardHubEnabled,
        ClampLayout(WorkLayout, WallViewEnabled),
        WallViewEnabled,
        ClampWallMode(WallDisplayMode),
        string.Equals(ReviewsBoard, ReviewsMine, StringComparison.Ordinal) ? ReviewsMine : ReviewsNeeds,
        FirstEach(ReviewsRepoOrder, MaxReviewRepos),
        FirstEach(ReviewsFoldedRepos, MaxReviewRepos * 2),
        FirstEach(ReviewsHiddenRepos, MaxReviewRepos),
        ClampViewed(ReviewsViewed),
        ClampSeenHeads(ReviewsSeenHeads),
        (ReviewsChat ?? new ReviewChatPrefs()).Clamp(),
        ReviewDraftPrefs.With(ReviewsDrafts, string.Empty, draft: null));

    private static WindowBounds? ClampWindow(WindowBounds? window) =>
        window is { } w && double.IsFinite(w.X) && double.IsFinite(w.Y) && double.IsFinite(w.Width) && double.IsFinite(w.Height)
            ? w with { Width = Math.Max(w.Width, MinWidth), Height = Math.Max(w.Height, MinHeight) }
            : null;

    // The newest 200 PRs with their non-blank files (the first 3000 of each) and fingerprints.
    private static Dictionary<string, IReadOnlyDictionary<string, string>> ClampViewed(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? viewed)
    {
        var kept = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (pull, files) in (viewed ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)).Reverse().Where(e => !string.IsNullOrWhiteSpace(e.Key) && e.Value is { Count: > 0 }).Take(MaxViewedPulls).Reverse())
        {
            kept[pull] = files.Where(static f => !string.IsNullOrWhiteSpace(f.Key) && !string.IsNullOrWhiteSpace(f.Value)).Take(MaxViewedFiles).ToDictionary(static f => f.Key, static f => f.Value, StringComparer.Ordinal);
        }

        return kept;
    }

    // The newest 1000 PRs with a non-blank head.
    private static Dictionary<string, string> ClampSeenHeads(IReadOnlyDictionary<string, string>? heads) =>
        (heads ?? new Dictionary<string, string>(StringComparer.Ordinal)).Reverse().Where(static e => !string.IsNullOrWhiteSpace(e.Key) && !string.IsNullOrWhiteSpace(e.Value)).Take(MaxSeenHeads).Reverse().ToDictionary(static e => e.Key, static e => e.Value, StringComparer.Ordinal);

    // The non-blank concept keys with their non-blank page keys (each once, the newest 200); the newest 2000 concepts.
    private static Dictionary<string, IReadOnlyList<string>> ClampSeenPages(IReadOnlyDictionary<string, IReadOnlyList<string>>? seen)
    {
        var kept = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (concept, keys) in (seen ?? new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)).Reverse().Where(e => !string.IsNullOrWhiteSpace(e.Key)).Take(MaxSeenConcepts).Reverse())
        {
            kept[concept] = Newest(keys, MaxSeenPagesPerConcept);
        }

        return kept;
    }

    // The non-blank entries, each once (at its first place), keeping the first 'max': an order list reads front to back.
    private static string[] FirstEach(IReadOnlyList<string>? entries, int max) =>
        [.. (entries ?? []).Where(static e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.Ordinal).Take(max)];

    // The non-blank entries, each once (at its newest place), keeping the newest 'max'.
    private static string[] Newest(IReadOnlyList<string>? entries, int max)
    {
        var kept = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = (entries?.Count ?? 0) - 1; i >= 0 && kept.Count < max; i--)
        {
            var entry = entries![i]; // why: Count is 0 when null, so the loop doesn't run
            if (!string.IsNullOrWhiteSpace(entry) && seen.Add(entry))
            {
                kept.Add(entry);
            }
        }

        kept.Reverse();
        return [.. kept];
    }

    /// <inheritdoc />
    public bool Equals(UiPreferences? other) =>
        other is not null
        && Version == other.Version
        && Equals(Window, other.Window)
        && SheetWidth.Equals(other.SheetWidth)
        && string.Equals(LastPage, other.LastPage, StringComparison.Ordinal)
        && SeenIds.SequenceEqual(other.SeenIds, StringComparer.Ordinal)
        && PaletteHistory.SequenceEqual(other.PaletteHistory, StringComparer.Ordinal)
        && TextScale.Equals(other.TextScale)
        && ReduceMotion == other.ReduceMotion
        && SameRest(other);

    private bool SameRest(UiPreferences other) =>
        SameSeenPages(SeenPages, other.SeenPages) && string.Equals(WorkView, other.WorkView, StringComparison.Ordinal) && string.Equals(LinearSince, other.LinearSince, StringComparison.Ordinal) && string.Equals(HomeLayout, other.HomeLayout, StringComparison.Ordinal)
        && LinearUpdatesCollapsed == other.LinearUpdatesCollapsed
        && BoardHubEnabled == other.BoardHubEnabled && string.Equals(WorkLayout, other.WorkLayout, StringComparison.Ordinal)
        && WallViewEnabled == other.WallViewEnabled && string.Equals(WallDisplayMode, other.WallDisplayMode, StringComparison.Ordinal)
        && SameReviews(other);

    private bool SameReviews(UiPreferences other) => SameQueue(other) && SameViewing(other);

    private bool SameQueue(UiPreferences other) =>
        string.Equals(ReviewsBoard, other.ReviewsBoard, StringComparison.Ordinal)
        && (ReviewsRepoOrder ?? []).SequenceEqual(other.ReviewsRepoOrder ?? [], StringComparer.Ordinal)
        && (ReviewsFoldedRepos ?? []).SequenceEqual(other.ReviewsFoldedRepos ?? [], StringComparer.Ordinal)
        && (ReviewsHiddenRepos ?? []).SequenceEqual(other.ReviewsHiddenRepos ?? [], StringComparer.Ordinal);

    private bool SameViewing(UiPreferences other) => SameViewed(ReviewsViewed, other.ReviewsViewed) && SameMap(ReviewsSeenHeads, other.ReviewsSeenHeads) && ReviewChatPrefs.Same(ReviewsChat, other.ReviewsChat) && SameMap(ReviewsDrafts, other.ReviewsDrafts);

    /// <summary>The map with <paramref name="key"/> set to <paramref name="value"/> and listed last (the newest), or gone when the value is null.</summary>
    internal static Dictionary<string, T> WithNewest<T>(IReadOnlyDictionary<string, T>? all, string key, T? value)
        where T : class
    {
        // why: a rebuilt dictionary lists its entries in the order added; Remove then add would reuse the old slot
        var next = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var (k, v) in all ?? new Dictionary<string, T>(StringComparer.Ordinal))
        {
            if (!string.Equals(k, key, StringComparison.Ordinal))
            {
                next[k] = v;
            }
        }

        if (value is not null)
        {
            next[key] = value;
        }

        return next;
    }

    private static bool SameMap<T>(IReadOnlyDictionary<string, T>? a, IReadOnlyDictionary<string, T>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a ?? new Dictionary<string, T>(StringComparer.Ordinal)).All(e => b is not null && b.TryGetValue(e.Key, out var v) && EqualityComparer<T>.Default.Equals(e.Value, v));

    private static bool SameViewed(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? a, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)).All(e => b is not null && b.TryGetValue(e.Key, out var files) && SameMap(e.Value, files));

    private static string ClampView(string view) => string.Equals(view, LinearView, StringComparison.Ordinal) ? LinearView : SindriView;

    private static string ClampHome(string layout) => string.Equals(layout, HomeRows, StringComparison.Ordinal) ? HomeRows : HomePanels;

    private static string ClampLayout(string layout, bool wallEnabled) =>
        string.Equals(layout, BoardLayout, StringComparison.Ordinal) ? BoardLayout
        : wallEnabled && string.Equals(layout, WallLayout, StringComparison.Ordinal) ? WallLayout
        : ListLayout;

    private static string ClampWallMode(string mode) =>
        string.Equals(mode, WallModeColumns, StringComparison.Ordinal) ? WallModeColumns : WallModeGrid;

    private static string? NonBlank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static bool SameSeenPages(IReadOnlyDictionary<string, IReadOnlyList<string>> a, IReadOnlyDictionary<string, IReadOnlyList<string>> b) =>
        a.Count == b.Count && a.All(e => b.TryGetValue(e.Key, out var keys) && e.Value.SequenceEqual(keys, StringComparer.Ordinal));

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Window, SheetWidth, LastPage, SeenIds.Count, PaletteHistory.Count, TextScale, ReduceMotion, SeenPages.Count);
}
