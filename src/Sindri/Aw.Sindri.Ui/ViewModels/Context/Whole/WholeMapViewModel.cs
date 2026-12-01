using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>
/// The Context page's first state (whole-map spec §3.1): the whole map, read when the page opens. Plain numbers and words; the view draws them.
/// It is loading while the read is in flight, ready with an answer (nodes in columns, or one tile per feature when the map is over the node budget),
/// or failed with Retry, keeping whatever was drawn before.
/// </summary>
internal sealed partial class WholeMapViewModel : ObservableObject
{
    /// <summary>The smallest scale the first open fits to: below it the whole map is too small to read, so the first open shows less than all of it.</summary>
    internal const double FirstOpenFloor = WholeDrillIn.MinZoom;

    /// <summary>The largest scale the map is drawn at: a small map is fitted up to twice its size so it fills a large window.</summary>
    internal const double MaxScale = 2.0;

    private readonly Func<TimeZoneInfo> _zone;

    internal WholeMapViewModel(Func<TimeZoneInfo>? zone = null)
    {
        _zone = zone ?? (() => TimeZoneInfo.Local);
        Panel = new NodePanelViewModel(LookUp, Jump);
        Pages.Expanded += (_, _) => NotePagesShown();   // Show all draws the rest of the rows: they count as shown too
        Panel.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(Panel.IsOpen), StringComparison.Ordinal) && !Panel.IsOpen && ShowAreaList)
            {
                ReturnFocus(_lastChosen);   // Esc shut the node's panel: back to the row it came from
            }

            if (HasConcept && (string.Equals(e.PropertyName, nameof(Panel.IsOpen), StringComparison.Ordinal) || string.Equals(e.PropertyName, nameof(Panel.Title), StringComparison.Ordinal)))
            {
                OnChanged(nameof(Crumbs));   // the node you are on is the last step
            }
        };
    }

    /// <summary>The side panel of the node a click pinned.</summary>
    internal NodePanelViewModel Panel { get; }

    /// <summary>Raised when a feature asks the camera to go to its tile or column.</summary>
    internal event EventHandler<ValueEventArgs<WholeRect>>? ZoomRequested;

    /// <summary>Raised when a tile (or its entry in the list) is opened: the page reads that feature in full (area=).</summary>
    internal event EventHandler<ValueEventArgs<string>>? AreaOpenRequested;

    /// <summary>Raised when the camera should show the whole world again.</summary>
    internal event EventHandler? FitRequested;

    /// <summary>Raised when a node of the map is clicked.</summary>
    internal event EventHandler<ValueEventArgs<string>>? NodeChosen;

    private (WholeMapView? Answer, WholeMapGeometry? Geometry, IReadOnlyList<WholeAreaTileViewModel> Areas)? _overview;

    /// <summary>Whether one feature is open in full.</summary>
    public bool IsAreaOpen { get; private set; }

    /// <summary>The open feature's label; empty on the overview.</summary>
    public string AreaTitle { get; private set; } = string.Empty;

    /// <summary>Where the map is, as a breadcrumb: "~" on the whole map, "~ / Billing" in an open feature, "~ / Starting points" on a query's answer. "~" goes back to the whole map.</summary>
    public IReadOnlyList<Crumb> Crumbs => CrumbList();

    /// <summary>Whether the crumb row is shown: only when there is a path to walk back along, not for the root alone.</summary>
    public bool ShowCrumbs => Crumbs.Count > 1;

    /// <summary>The breadcrumb's name.</summary>
    public string CrumbsName { get; } = Labels.ContextMapCrumbsName;

    /// <summary>Raised when "~" is pressed: the page goes back to the whole map.</summary>
    internal event EventHandler? HomeRequested;

    /// <summary>"~" was pressed.</summary>
    internal void GoHome() => HomeRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Whether the first read has ended with an answer.</summary>
    public bool IsReady { get; private set; }

    /// <summary>Whether a read is in flight.</summary>
    public bool IsLoading { get; private set; }

    /// <summary>Whether the latest read failed.</summary>
    public bool IsFailed { get; private set; }

    /// <summary>The line over the stage while reading.</summary>
    public string LoadingText { get; } = Labels.ContextWholeLoading;

    /// <summary>The failure line.</summary>
    public string FailedText { get; private set; } = Labels.ContextWholeFailed;

    /// <summary>The Retry button's words.</summary>
    public string RetryText { get; } = Labels.ContextWholeRetry;

    /// <summary>The answer drawn; null before the first.</summary>
    internal WholeMapView? Answer { get; private set; }

    /// <summary>Where everything sits; null before the first answer.</summary>
    internal WholeMapGeometry? Geometry { get; private set; }

    /// <summary>The head: "Context · the whole map · v3"; empty before the first answer.</summary>
    public string Head { get; private set; } = string.Empty;

    /// <summary>The note over the map: that an open feature is cut at the cap; empty otherwise.</summary>
    public string ByAreaNote { get; private set; } = string.Empty;

    /// <summary>Whether the note shows.</summary>
    public bool HasNote => ByAreaNote.Length > 0;

    /// <summary>Whether the map is drawn by feature (tiles) rather than node by node.</summary>
    public bool ByArea => Geometry?.ByArea == true;

    /// <summary>The accessible name of the map: the bands drawn, top to bottom, with what each holds (#1281: what a screen reader and the UI checks read off the canvas). It follows a drill, a search and a zoom on an answer (issue 4306).</summary>
    public string CanvasName => Shown is { Bands.Count: > 0 } geometry
        ? Labels.ContextWholeCanvasBands(geometry.Bands.OrderBy(b => b.Top).Select(b => (NodeBands.Title(b.Band), b.Meta)))
        : Labels.ContextWholeCanvasName;

    /// <summary>What the stage of an opened area shows (#3674): the canvas up to <see cref="WholeDrillIn.CanvasNodeCap"/> nodes, the ranked list above.</summary>
    internal WholeStage Stage { get; private set; } = WholeStage.Canvas;

    /// <summary>Completes when the layout of the opened area is done (#3674: it runs off the UI thread, after the list is drawn from the answer).</summary>
    internal Task AreaLaidOut { get; private set; } = Task.CompletedTask;

    /// <summary>The key of the area that is open; empty when none is.</summary>
    internal string AreaKey { get; private set; } = string.Empty;

    /// <summary>The page of the open area on screen (1-based).</summary>
    internal int AreaPage { get; private set; } = 1;

    /// <summary>How many pages the open area has.</summary>
    internal int AreaPages { get; private set; } = 1;

    /// <summary>The features, in the order the map shows them.</summary>
    public IReadOnlyList<WholeAreaTileViewModel> Areas { get; private set; } = [];

    /// <summary>The scale the first open fits the world to: the fit, never below <see cref="FirstOpenFloor"/>.</summary>
    /// <param name="fit">The scale that shows the whole world.</param>
    /// <returns>The scale to open at.</returns>
    internal static double FirstOpenScale(double fit) => Math.Clamp(fit, FirstOpenFloor, MaxScale);

    /// <summary>A read starts: a quiet row over the stage; whatever was drawn stays.</summary>
    internal void Loading()
    {
        (IsLoading, IsFailed) = (true, false);
        PagesFollow(answer: null);
        Changed();
    }

    /// <summary>A read ended with something other than an answer or a failure (no map yet): nothing to show and nothing pending.</summary>
    internal void Quiet()
    {
        (IsLoading, IsFailed) = (false, false);
        Changed();
    }

    /// <summary>A read failed: the failure line with Retry, keeping what was drawn.</summary>
    /// <param name="timedOut">Whether the read passed the app's deadline: the line says so.</param>
    internal void Failed(bool timedOut = false)
    {
        (IsLoading, IsFailed) = (false, true);
        FailedText = timedOut ? Labels.ContextWholeTimedOut : Labels.ContextWholeFailed;
        PagesFollow(answer: null, failed: true);
        Changed();
    }

    /// <summary>A read ended: the answer is drawn.</summary>
    /// <param name="answer">The whole map.</param>
    internal void Show(WholeMapView answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.ConceptList is { } list && HasConcept)
        {
            ShowConceptList(answer, list);
            return;
        }

        (_overview, _beforeZoom, IsAreaOpen, AreaTitle) = (null, null, false, string.Empty);
        (HitKeys, IsZoomed, MoreTouchedText, _zoomSet) = (new HashSet<string>(StringComparer.Ordinal), false, string.Empty, null);
        (SearchActive, NoMatches, _searchSet) = (false, false, null);
        Answer = answer;
        (ListLoading, IsListFailed) = (false, false);
        Geometry = WholeMapLayout.Place(answer);
        ForgetHighlight();
        Head = Labels.ContextWholeHead(answer.MapVersion);
        _size = (answer.Counts.Nodes, answer.Counts.Edges, TimeZoneInfo.ConvertTime(answer.AsOf, _zone()));
        Areas = HomedAreas.Tiles(answer.Areas, answer.Nodes ?? [], Geometry.Order, OpenArea);
        (IsReady, IsLoading, IsFailed) = (true, false, false);
        PagesFollow(answer);
        FitFromScratch();
        Changed();
        NotePagesShown();   // a Why drill that stayed open over the read lists the new answer's pages
    }

    /// <summary>Opens a feature (a click on its tile, Enter on its entry in the list): on the overview the page reads it in full; on a node-level map the camera goes to its column.</summary>
    /// <param name="key">The area's key.</param>
    internal void OpenArea(string key)
    {
        if (ByArea && !IsAreaOpen)
        {
            AreaOpenRequested?.Invoke(this, new ValueEventArgs<string>(key));
        }
        else if (Geometry is { } geometry && TargetOf(geometry, key) is { } target)
        {
            ZoomRequested?.Invoke(this, new ValueEventArgs<WholeRect>(target));
        }
    }

    /// <summary>One feature was read in full: its items are drawn alone, with a way back to all of them; the overview it came from is kept.</summary>
    /// <param name="answer">The answer for that feature.</param>
    internal void ShowArea(WholeMapView answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.Area is not { } opened)
        {
            return;
        }

        _overview ??= (Answer, Geometry, Areas);
        Answer = answer;
        (ListLoading, IsListFailed) = (false, false);
        Geometry = null;   // the list draws from the answer now; the canvas follows once its layout is done, off the UI thread
        Stage = opened.Pages > 1 ? WholeStage.List : WholeDrillIn.StageFor(answer.Nodes?.Count ?? 0);   // every page of a paged area is the list: the pager lives there, so a short last page keeps its way back
        (AreaKey, AreaPage, AreaPages) = (opened.Key, opened.Page, opened.Pages);
        ForgetHighlight();
        var label = answer.Areas.FirstOrDefault(a => string.Equals(a.Key, opened.Key, StringComparison.Ordinal))?.Label ?? opened.Key;
        AreaTitle = label;
        ByAreaNote = string.Empty;   // a page is not a cut: the paging line says where you are
        Areas = [];
        IsAreaOpen = true;
        (IsLoading, IsFailed) = (false, false);
        FitFromScratch();
        Changed();
        AreaLaidOut = Stage == WholeStage.Canvas ? LayOutArea(answer) : Task.CompletedTask;   // last: the layout's continuation reads IsAreaOpen
    }

    /// <summary>Goes back from one feature to all of them.</summary>
    internal void CloseArea()
    {
        if (_overview is not { } overview)
        {
            return;
        }

        _layoutRun++;   // a layout still running is for the area that was closed
        var came = AreaKey;
        (Answer, Geometry, Areas) = overview;
        (Stage, AreaKey, AreaPage, AreaPages, AreaLaidOut) = (WholeStage.Canvas, string.Empty, 1, 1, Task.CompletedTask);
        (ListLoading, IsListFailed) = (false, false);   // a page turn still being read is dropped, so its skeleton rows or failure line go with the area
        ForgetHighlight();
        _overview = null;
        IsAreaOpen = false;
        AreaTitle = string.Empty;
        ByAreaNote = string.Empty;
        FitFromScratch();
        Changed();
        ReturnFocus(came);   // Esc lands on the tile the area was opened from
    }

    /// <summary>A node was clicked.</summary>
    /// <param name="key">The node's key.</param>
    internal void ChooseNode(string key) => NodeChosen?.Invoke(this, new ValueEventArgs<string>(key));

    private static WholeRect? TargetOf(WholeMapGeometry geometry, string key) =>
        geometry.Tiles.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.Ordinal))?.Rect
        ?? geometry.Columns.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.Ordinal))?.Rect;

    /// <summary>Counts the times a new world was put on the stage (an answer, a concept list, an area opened or closed, an area's first layout). The view fits the camera from scratch on each count and on nothing else: a bulk <see cref="Head"/> change must never move a camera the person or a search just moved.</summary>
    internal int FitGeneration { get; private set; }

    private void FitFromScratch()
    {
        FitGeneration++;
        OnChanged(nameof(FitGeneration));
    }

    private void Changed()
    {
        foreach (var name in (string[])[nameof(IsReady), nameof(IsLoading), nameof(IsFailed), nameof(FailedText), nameof(Head), nameof(ByAreaNote), nameof(HasNote), nameof(SizeText), nameof(ByArea), nameof(Areas), nameof(IsAreaOpen), nameof(AreaTitle), nameof(IsZoomed), nameof(Crumbs), nameof(ShowCrumbs), nameof(MoreTouchedText), nameof(HasMoreTouched), nameof(Items), nameof(SelectedItem), nameof(CanvasName), nameof(BandButtons), nameof(ShowBandButtons), nameof(IsDrilled), nameof(ShowPages), nameof(ShowAreaList), nameof(ShowListBody), nameof(ListLoading), nameof(IsListFailed), nameof(IsSearchList), nameof(ShowAreaTiles), nameof(ShowStageTools), nameof(AreaTiles), nameof(AreaTilesHead), nameof(IsConceptList), nameof(ConceptTabs), nameof(ShowConceptEmpty), nameof(ShowConceptMap), nameof(ConceptMapText), nameof(ConceptMapNote), nameof(HasAreaPages), nameof(AreaPageText), nameof(CanPreviousPage), nameof(CanNextPage), nameof(ShowAreaBar), nameof(AreaBarText), nameof(ShowMoreOutOfView), nameof(MoreOutOfViewText)])
        {
            OnChanged(name);
        }
    }
}
