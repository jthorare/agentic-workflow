using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>
/// An opened concept's Map tab (<see cref="WholeMapViewModel"/>, continued; #4830): the sixth tab, after Pages. It reads the concept with <c lang="text">tab=map</c>, a cut of the concept's
/// nodes (the server keeps the top few by links), and draws it in the list's place. The member list answer stays in <see cref="Answer"/>, so the tab strip stays; the map answer
/// lives apart, like the Pages tab's section does.
/// </summary>
internal sealed partial class WholeMapViewModel
{
    private const string MapTabKey = "map";

    private bool _mapTab;
    private WholeMapView? _conceptMap;
    private int _mapRun;

    /// <summary>Raised when the Map tab wants the concept's cut map read: on the tab's click, on Try again, and when the list was read again under it from a newer map.</summary>
    internal event EventHandler? ConceptMapRequested;

    /// <summary>Gets a value indicating whether the Map tab is the chosen one on a concept's list.</summary>
    internal bool IsMapTab => _mapTab && IsConceptList;

    /// <summary>Gets where the Map tab stands.</summary>
    internal ConceptMapState ConceptMapState { get; private set; }

    /// <summary>Gets a value indicating whether the Map tab's body shows in the list's place: the canvas, or its loading, failure or empty line.</summary>
    public bool ShowConceptMap => IsMapTab;

    /// <summary>Gets the map version of the cut map on screen; empty when none is.</summary>
    internal string ConceptMapVersion => _conceptMap?.MapVersion ?? string.Empty;

    /// <summary>Gets where the cut map's nodes and edges sit; null until the layout is done.</summary>
    internal WholeMapGeometry? ConceptMapGeometry { get; private set; }

    /// <summary>Completes when the layout of the cut map is done (it runs off the UI thread).</summary>
    internal Task ConceptMapLaidOut { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the line over the Map tab's canvas: the cut ("Top 40 of 2,147 nodes, most linked first"), or the loading, failure or empty line.</summary>
    public string ConceptMapText => ConceptMapState switch
    {
        ConceptMapState.Loading => Labels.ContextWholeConceptMapLoading,
        ConceptMapState.Failed => Labels.ContextWholeConceptMapFailed,
        ConceptMapState.Empty => Labels.ContextWholeConceptMapEmpty,
        ConceptMapState.Ready when _conceptMap is { ConceptMap: { } cut } map => Labels.ContextWholeConceptMapCut((map.Nodes?.Count ?? 0, cut.Nodes), (map.Edges?.Count ?? 0, cut.Edges)),
        ConceptMapState.Ready => string.Empty,
        ConceptMapState.None => string.Empty,
        _ => throw new ArgumentOutOfRangeException(nameof(ConceptMapState), ConceptMapState, message: null),
    };

    /// <summary>Gets the note under the cut line when the kept nodes have no link among them; empty otherwise.</summary>
    public string ConceptMapNote => ConceptMapState == ConceptMapState.Ready && _conceptMap is { ConceptMap: { } cut } map && (map.Edges?.Count ?? 0) == 0
        ? Labels.ContextWholeConceptMapNoLinks(cut.Cap)
        : string.Empty;

    /// <summary>Gets a value indicating whether the Map tab's loading line shows.</summary>
    public bool IsConceptMapLoading => IsMapTab && ConceptMapState == ConceptMapState.Loading;

    /// <summary>Gets a value indicating whether the Map tab's failure line, with Try again (<see cref="RetryConceptMap"/>, <see cref="RetryText"/>), shows.</summary>
    public bool IsConceptMapFailed => IsMapTab && ConceptMapState == ConceptMapState.Failed;

    /// <summary>Gets a value indicating whether the Map tab's empty line shows.</summary>
    public bool IsConceptMapEmpty => IsMapTab && ConceptMapState == ConceptMapState.Empty;

    /// <summary>Gets a value indicating whether the cut map's canvas and its cut line show.</summary>
    public bool IsConceptMapReady => IsMapTab && ConceptMapState == ConceptMapState.Ready;

    /// <summary>Gets the loading line.</summary>
    public static string ConceptMapLoadingText => Labels.ContextWholeConceptMapLoading;

    /// <summary>Gets the failure line.</summary>
    public static string ConceptMapFailedText => Labels.ContextWholeConceptMapFailed;

    /// <summary>Gets the empty line.</summary>
    public static string ConceptMapEmptyText => Labels.ContextWholeConceptMapEmpty;

    /// <summary>Gets the accessible name of the cut map's canvas.</summary>
    public static string ConceptMapName => Labels.ContextWholeConceptMapName;

    // The Map tab: it has no count; a concept that holds nothing has nothing to draw.
    private ConceptTabItem MapTabOf(WholeConceptList list) => new(MapTabKey, Labels.ContextWholeConceptMapTab, _mapTab, CanChoose: TotalOf(list) > 0);

    /// <summary>Try again on the Map tab's failure line: the cut map is read again.</summary>
    internal void RetryConceptMap()
    {
        if (IsMapTab)
        {
            ReadMap();
        }
    }

    /// <summary>The read for the Map tab began again (a newer read or a retry): the tab shows its loading line unless a map is drawn already.</summary>
    internal void ConceptMapLoading()
    {
        if (IsMapTab && ConceptMapState != ConceptMapState.Ready)
        {
            ConceptMapState = ConceptMapState.Loading;
            ConceptMapChanged();
        }
    }

    /// <summary>The read for the Map tab failed: the failure line with Try again. Dropped when the tab was left.</summary>
    internal void ConceptMapFailed()
    {
        if (IsMapTab)
        {
            ConceptMapState = ConceptMapState.Failed;
            ConceptMapChanged();
        }
    }

    /// <summary>The concept's cut map was read for the Map tab: it is laid out and drawn. An answer that lands after the tab was left is dropped; one without a cut map is a failure.</summary>
    /// <param name="answer">The concept's map, read with <c lang="text">tab=map</c>.</param>
    internal void DrawConceptMap(WholeMapView answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (!IsMapTab)
        {
            return;
        }

        if (answer.ConceptMap is null)
        {
            ConceptMapFailed();   // a server that treats tab=map as the All list: no blank canvas
            return;
        }

        _conceptMap = answer;
        if ((answer.Nodes?.Count ?? 0) == 0)
        {
            (ConceptMapGeometry, ConceptMapState) = (null, ConceptMapState.Empty);
            _mapRun++;
            ConceptMapChanged();
            return;
        }

        ConceptMapLaidOut = LayOutConceptMap(answer);
    }

    // Places the cut map on a pool thread and draws it when it is back, unless the tab was left or a newer answer was laid out meanwhile.
    private async Task LayOutConceptMap(WholeMapView answer)
    {
        var run = ++_mapRun;
        var placed = await Task.Run(() => WholeMapLayout.PlaceConceptMap(answer, ViewWidth, ViewStage.Width, ViewStage.Height)).ConfigureAwait(true);
        if (run == _mapRun && IsMapTab)
        {
            (ConceptMapGeometry, ConceptMapState) = (placed, ConceptMapState.Ready);
            FitFromScratch();
            ConceptMapChanged();
        }
    }

    // The Map tab was turned on or off by a press. Turning it on shows the loading line over the list at once; turning it off forgets the cut map.
    private void SetMapTab(bool on)
    {
        if (_mapTab == on)
        {
            return;
        }

        _mapTab = on;
        if (on)
        {
            ConceptMapState = ConceptMapState.Loading;
        }
        else
        {
            ResetConceptMap();
        }

        OnChanged(nameof(ConceptTabs));
        OnChanged(nameof(ShowListBody));
        ConceptMapChanged();
    }

    private void ReadMap()
    {
        ConceptMapLoading();
        ConceptMapRequested?.Invoke(this, EventArgs.Empty);
    }

    // The cut map is gone: another concept, a list tab, or the page was left. A layout still running is for a map that is gone.
    private void ResetConceptMap()
    {
        (_mapTab, _conceptMap, ConceptMapState, ConceptMapGeometry) = (false, null, ConceptMapState.None, null);
        _mapRun++;
        ConceptMapLaidOut = Task.CompletedTask;
    }

    // A list answer landed under the Map tab: a map that failed, or was cut from an older map version, is read again; one being read is left alone.
    private bool MapNeedsRead(string listVersion) =>
        _mapTab && (ConceptMapState == ConceptMapState.Failed
            || (ConceptMapState is ConceptMapState.Ready or ConceptMapState.Empty && !string.Equals(_conceptMap?.MapVersion, listVersion, StringComparison.Ordinal)));

    private void ConceptMapChanged()
    {
        foreach (var name in (string[])[nameof(ShowConceptMap), nameof(ConceptMapText), nameof(ConceptMapNote), nameof(ConceptMapGeometry), nameof(ConceptMapState), nameof(IsConceptMapLoading), nameof(IsConceptMapFailed), nameof(IsConceptMapEmpty), nameof(IsConceptMapReady)])
        {
            OnChanged(name);
        }
    }
}
