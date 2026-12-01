namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>A search's filter on the whole map: the pure decision of what stays drawn. The kept nodes and tiles, the edges between them, and the columns and bands that still hold one, each band counting what it still holds; the rest is gone, not dimmed.</summary>
internal static class WholeMapFilter
{
    /// <summary>The geometry cut down to some keys. The world stays whole, so lanes and coordinates do not move.</summary>
    /// <param name="geometry">The whole map's geometry.</param>
    /// <param name="keep">The keys to keep: the matches and the keys one edge away.</param>
    /// <returns>The geometry holding only the kept nodes and tiles, and the edges with both ends kept.</returns>
    internal static WholeMapGeometry Keep(WholeMapGeometry geometry, IReadOnlySet<string> keep)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(keep);
        var nodes = geometry.Nodes.Where(n => keep.Contains(n.Key)).ToList();
        var areas = nodes.Select(n => n.AreaIndex).ToHashSet();
        var tiles = geometry.Tiles.Where(t => keep.Contains(t.Key)).ToList();
        var tileBands = tiles.SelectMany(t => t.BandCells).Select(c => c.Band).ToHashSet();   // a kept tile's cells sit in their bands too
        return geometry with
        {
            Nodes = nodes,
            Tiles = tiles,
            Edges = [.. geometry.Edges.Where(e => keep.Contains(e.From) && keep.Contains(e.To))],
            AreaEdges = [.. geometry.AreaEdges.Where(e => keep.Contains(e.From) && keep.Contains(e.To))],
            Columns = [.. geometry.Columns.Where(c => areas.Contains(c.AreaIndex))],
            Bands = [.. geometry.Bands
                .Where(b => tileBands.Contains(b.Band) || nodes.Exists(n => n.Rect.CenterY >= b.Top && n.Rect.CenterY <= b.Top + b.Height))
                .Select(b => b with { Meta = NodeBands.MetaOfDrawn(nodes, tiles, b.Band) })],   // a heading counts what is drawn, not the whole map (issue 4306)
        };
    }

    /// <summary>The box the camera and the minimap fit: the kept nodes and tiles, padded, cut sideways to the columns that hold them; the whole world when nothing is kept.</summary>
    /// <param name="shown">The filtered geometry.</param>
    /// <param name="world">The whole world, for when nothing is kept.</param>
    /// <returns>The box.</returns>
    internal static WholeRect FitBox(WholeMapGeometry shown, WholeRect world)
    {
        ArgumentNullException.ThrowIfNull(shown);
        var rects = shown.Nodes.Select(n => n.Rect).Concat(shown.Tiles.Select(t => t.Rect)).ToList();
        return rects.Count == 0 ? world : BoxAround(shown, rects);
    }

    /// <summary>
    /// The one place a camera box is built while a filter is on (issues 4610, 4633): the padded box round some cards, cut sideways to the columns that
    /// hold them, so a neighbour's column is not in the box. The top and the bottom are the cards' own: a heading is kept in view by the canvas, which
    /// draws it at the top of the stage while its column is on screen, so a card low in a tall column does not zoom the map out to reach it.
    /// </summary>
    /// <param name="shown">What is drawn: the columns that hold a card bound the box's sides. The map by feature has no columns, so its box is the cards' alone.</param>
    /// <param name="rects">The cards the camera goes to.</param>
    /// <returns>The box; no box when there are no cards.</returns>
    internal static WholeRect BoxAround(WholeMapGeometry shown, IReadOnlyList<WholeRect> rects)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(rects);
        if (rects.Count == 0)
        {
            return default;
        }

        var box = WholeZoomBox.Around(rects);
        var holding = shown.Columns.Where(c => rects.Any(r => InColumn(c, r))).ToList();
        if (holding.Count == 0 || !rects.All(r => shown.Columns.Any(c => InColumn(c, r))))
        {
            return box;   // a card in no column would fall off a box cut to the columns
        }

        var (left, right) = (Math.Max(box.X, holding.Min(c => c.Rect.X)), Math.Min(box.Right, holding.Max(c => c.Rect.Right)));
        return new WholeRect(left, box.Y, right - left, box.Height);
    }

    private static bool InColumn(AreaColumn column, WholeRect rect) => rect.CenterX >= column.Rect.X && rect.CenterX <= column.Rect.Right;

    /// <summary>The strip a column's heading is drawn in: the column's top edge, as wide as the column and as high as the layout's heading.</summary>
    /// <param name="column">The column.</param>
    /// <returns>The strip.</returns>
    internal static WholeRect Heading(AreaColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return new WholeRect(column.Rect.X, column.Rect.Y, column.Rect.Width, WholeMapLayout.HeaderHeight);
    }
}
