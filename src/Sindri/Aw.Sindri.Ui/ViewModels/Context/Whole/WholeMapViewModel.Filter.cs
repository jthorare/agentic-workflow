namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>The whole map's search filter (<see cref="WholeMapViewModel"/>, continued): while a search is on, only its matches and their direct links are drawn and can be hit.</summary>
internal sealed partial class WholeMapViewModel
{
    private (WholeMapGeometry Source, HashSet<string> Keep, WholeMapGeometry Shown)? _filtered;

    // The whole map's totals as served and when it was built, in the zone's time; null before the first answer.
    private (int Items, int Links, DateTimeOffset Built)? _size;

    private HashSet<string>? Kept => _searchSet ?? _zoomSet;

    /// <summary>What is drawn and hit: the whole geometry, or while a search is on or the camera is on a query's answer, the matches and their direct links; null before the first answer.</summary>
    internal WholeMapGeometry? Shown => Drilled(Searched);

    // The geometry before a drill cuts it: the whole one, or the search's or the camera's set.
    private WholeMapGeometry? Searched
    {
        get
        {
            if (Geometry is not { } geometry || Kept is not { } keep)
            {
                return Geometry;
            }

            if (_filtered is not { } cached || !ReferenceEquals(cached.Source, geometry) || !ReferenceEquals(cached.Keep, keep))
            {
                _filtered = cached = (geometry, keep, WholeMapFilter.Keep(geometry, keep));
            }

            return cached.Shown;
        }
    }

    /// <summary>
    /// The map's size and age: "412 items · 655 links · built 23 Oct 2026 06:00"; empty before the first answer. While a search or a zoom on an answer
    /// filters the map it counts what is drawn against the whole: "13 of 412 items · 12 of 655 links · built ..." (issue 4306). The links number counts only
    /// links that have a line at rest (<see cref="WholeEdgeSelection.HasLine"/>, issue 4618), unfiltered too, so a hover or pin that draws more lines never moves it.
    /// Computed, so no copy goes stale.
    /// </summary>
    public string SizeText => _size is not { } size ? string.Empty
        : Kept is null ? Labels.ContextWholeSize(size.Items, Geometry is { } whole ? Math.Min(WholeEdgeSelection.LinesDrawn(whole), size.Links) : size.Links, size.Built)
        : Shown is not { } shown ? Labels.ContextWholeSize(size.Items, size.Links, size.Built)
        : Labels.ContextWholeSizeFiltered((Math.Min(DrawnItems(shown), size.Items), size.Items), (Math.Min(WholeEdgeSelection.LinesDrawn(shown), size.Links), size.Links), size.Built);

    // The items drawn: each node, and what each tile holds.
    private static int DrawnItems(WholeMapGeometry shown) => shown.Nodes.Count + shown.Tiles.Sum(t => t.Members);

    // The filter was set or lifted: everything that reads the drawn set follows, the count line and the canvas's name with it (issue 4306).
    private void FilterChanged()
    {
        foreach (var name in (string[])[nameof(Shown), nameof(Items), nameof(SizeText), nameof(CanvasName)])
        {
            OnChanged(name);
        }
    }

    /// <summary>The box the camera fits and the minimap shows: the filtered set while a search is on, else the whole world.</summary>
    internal WholeRect? FitBox => Geometry is { } geometry && Shown is { } shown ? (Kept is null && !IsDrilled ? geometry.World : WholeMapFilter.FitBox(shown, geometry.World)) : null;
}
