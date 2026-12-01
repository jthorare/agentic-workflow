namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>
/// Where the link labels of the whole map end up (#3678): each on a free stretch between its two nodes, then spread so none lies on another. A link whose
/// line passes through a third node gets its label on the middle of its stretch or not at all (#4677).
/// </summary>
internal static class WholePillLayout
{
    /// <summary>Decides the labels the canvas draws.</summary>
    /// <param name="geometry">The map's geometry.</param>
    /// <param name="drawn">The edges drawn.</param>
    /// <param name="focus">The hovered or pinned node, or null.</param>
    /// <param name="box">The size of a label's box from its words, in world units.</param>
    /// <returns>The labels that have a place, each centred where it is drawn.</returns>
    internal static IReadOnlyList<WholePill> Place(WholeMapGeometry geometry, IReadOnlyList<PlacedEdge> drawn, string? focus, Func<string, (double Width, double Height)> box)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(drawn);
        ArgumentNullException.ThrowIfNull(box);
        var rects = Obstacles(geometry);
        List<WholeRect> nodes = [.. geometry.Nodes.Select(n => n.Rect)];   // apart from the headings: a label never slides beside a node its line passes through (#4677)
        var byKey = new Dictionary<string, WholeRect>(StringComparer.Ordinal);
        foreach (var node in geometry.Nodes)
        {
            _ = byKey.TryAdd(node.Key, node.Rect);
        }

        var pills = new List<WholePill>();
        foreach (var edge in drawn.Where(e => WholeEdgeSelection.ShowsPill(e, drawn.Count, focus)))
        {
            var style = WholeEdgeStyle.Of(edge);
            var (width, height) = box(style.Pill);
            if (byKey.TryGetValue(edge.From, out var from) && byKey.TryGetValue(edge.To, out var to) && LinkLabelPlacer.Place(from, to, (width, height), (rects, nodes), (edge.X1, edge.Y1, edge.X2, edge.Y2)) is { } at)
            {
                pills.Add(new WholePill(style, at.CenterX, at.CenterY, width, height));
            }
        }

        return WholePillPlacer.Place(pills, rects);
    }

    /// <summary>
    /// Everything a link label must keep off (#4442, #4581): every node, every heading strip and every tile the canvas draws. The one list: a new kind of heading goes in
    /// here, and LinkLabelObstaclesTests checks every layout against it.
    /// </summary>
    /// <param name="geometry">The map's geometry.</param>
    /// <returns>The nodes, each band's heading row, each column's header, each heading of an opened area (its sub-groups' too) and each tile.</returns>
    internal static IReadOnlyList<WholeRect> Obstacles(WholeMapGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        return
        [
            .. geometry.Nodes.Select(n => n.Rect),
            .. geometry.Bands.Select(b => new WholeRect(0, b.LaneTop, geometry.World.Width, WholeMapLayout.LaneLabel)),
            .. geometry.Columns.Select(c => new WholeRect(c.Rect.X, c.Rect.Y, c.Rect.Width, WholeMapLayout.HeaderHeight)),
            .. (geometry.AreaBands ?? []).Select(b => b.Rect),
            .. geometry.Tiles.Select(t => t.Rect),
        ];
    }
}
