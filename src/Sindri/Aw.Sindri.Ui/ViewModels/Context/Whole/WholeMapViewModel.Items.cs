using Aw.Sindri.Contracts.Context;

namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>The map's accessible list (<see cref="WholeMapViewModel"/>, continued; UX pass C-3): what the canvas draws, as items a keyboard and a screen reader reach. Enter on one does what a click on the map does.</summary>
internal sealed partial class WholeMapViewModel
{
    private (WholeMapGeometry Source, IReadOnlyList<MapItemViewModel> Items)? _items;
    private (WholeMapView? Source, IReadOnlyList<MapItemViewModel> Items)? _listed;

    /// <summary>The list's name.</summary>
    public string ItemsName { get; } = Labels.ContextMapItems;

    /// <summary>What the canvas draws now, in reading order: the features of the overview, or the nodes.</summary>
    public IReadOnlyList<MapItemViewModel> Items => _hits is { } hits ? SearchRows(hits) : ShowAreaList ? ListedRows() : Shown is { } shown ? ShownRows(shown) : [];

    private IReadOnlyList<MapItemViewModel> ListedRows()
    {
        if (_listed is not { } have || !ReferenceEquals(have.Source, Answer))
        {
            IReadOnlyList<MapItemViewModel> rows = [.. (Answer?.Nodes ?? []).Select(n => new MapItemViewModel(n.Key, n.Label, Labels.ContextMapItemName(n.Label, n.Kind), IsTile: false))];
            _listed = have = (Answer, rows);
        }

        return have.Items;
    }

    private IReadOnlyList<MapItemViewModel> ShownRows(WholeMapGeometry shown)
    {
        if (_items is not { } cached || !ReferenceEquals(cached.Source, shown))
        {
            IReadOnlyList<MapItemViewModel> built = shown.ByArea
                ? [.. shown.Tiles.Select(t => new MapItemViewModel(t.Key, t.Label, Labels.ContextMapItemName(t.Label, Labels.ContextWholeMembers(t.Members)), IsTile: true))]
                : [.. shown.Nodes
                    .OrderByDescending(n => n.Confirmed).ThenByDescending(n => n.Confidence).ThenBy(PathOf, StringComparer.Ordinal)
                    .Select(n => new MapItemViewModel(n.Key, n.Label, Labels.ContextMapItemName(n.Label, n.Kind), IsTile: false) { Path = PathOf(n) })];
            _items = cached = (shown, built);
        }

        return cached.Items;
    }

    // A file's full path: a code node's key carries it ("code:src/ledger/Events.cs"); a doc's label is it. Any other node has none.
    private static string PathOf(PlacedNode node) => node.Key.StartsWith("code:", StringComparison.Ordinal)
        ? node.Key["code:".Length..]
        : node.Label.Contains('/', StringComparison.Ordinal) ? node.Label : string.Empty;

    /// <summary>The item the pinned node or feature is, so the list follows the map.</summary>
    public MapItemViewModel? SelectedItem => Pinned is { } key ? Items.FirstOrDefault(i => string.Equals(i.Key, key, StringComparison.Ordinal)) : null;

    /// <summary>Enter or a click on an item: the same as a click on the map. A feature of the overview opens; a node is pinned, the camera centres on it and its panel opens.</summary>
    /// <param name="item">The item.</param>
    internal void ChooseItem(MapItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        Chose(item.Key);
        if (item.IsTile)
        {
            Pinned = item.Key;
            Refocus();
            OpenArea(item.Key);
        }
        else if (Geometry is null || IsSearchList)
        {
            ChooseNode(item.Key);   // the list stage has no canvas to centre on: the click is the node's panel
        }
        else
        {
            Jump(item.Key);
        }
    }
}
