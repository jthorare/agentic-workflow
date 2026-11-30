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

    /// <summary>The box the camera and the minimap fit: the kept nodes and tiles, padded, with the heading of every column still drawn; the whole world when nothing is kept.</summary>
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
    /// The one place a camera box is built while a filter is on (issue 4610): the padded box round some cards, grown to hold the heading of every column
    /// still drawn. The fit and the zoom requests both come here, so no box leaves a heading cut off at the top of the map.
    /// </summary>
    /// <param name="shown">What is drawn: its columns' headings go into the box. The map by feature has no columns, so its box is the cards' alone.</param>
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
        var (left, top, right, bottom) = (box.X, box.Y, box.Right, box.Bottom);
        foreach (var heading in shown.Columns.Select(Heading))
        {
            // The margin the whole world keeps round a heading: a long label grows up out of its strip.
            (left, top) = (Math.Min(left, heading.X - WholeMapLayout.Margin), Math.Min(top, heading.Y - WholeMapLayout.Margin));
            (right, bottom) = (Math.Max(right, heading.Right + WholeMapLayout.Margin), Math.Max(bottom, heading.Bottom + WholeMapLayout.Margin));
        }

        return new WholeRect(left, top, right - left, bottom - top);
    }

    /// <summary>The strip a column's heading is drawn in: the column's top edge, as wide as the column and as high as the layout's heading.</summary>
    /// <param name="column">The column.</param>
    /// <returns>The strip.</returns>
    internal static WholeRect Heading(AreaColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return new WholeRect(column.Rect.X, column.Rect.Y, column.Rect.Width, WholeMapLayout.HeaderHeight);
    }
}
