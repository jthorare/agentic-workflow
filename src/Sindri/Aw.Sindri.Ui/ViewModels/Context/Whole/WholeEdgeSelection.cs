namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>Which node edges are drawn (q86): the ones inside one area that show (not a same-row link under its cards), and every edge of the hovered or pinned node. The rest would be a hairball.</summary>
internal static class WholeEdgeSelection
{
    /// <summary>Above this many drawn edges, a pill shows only on the focused node's edges.</summary>
    internal const int PillLimit = 12;

    // Centres less than this far apart up and down are one row, px.
    private const double SameRow = 1;

    /// <summary>The edges to draw.</summary>
    /// <param name="edges">Every node edge.</param>
    /// <param name="nodes">The placed nodes.</param>
    /// <param name="focus">The hovered or pinned node, or null.</param>
    /// <returns>The edges inside an area, plus the focused node's.</returns>
    internal static IReadOnlyList<PlacedEdge> Visible(IReadOnlyList<PlacedEdge> edges, IReadOnlyList<PlacedNode> nodes, string? focus)
    {
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentNullException.ThrowIfNull(nodes);
        var byKey = nodes.ToDictionary(n => n.Key, StringComparer.Ordinal);
        return [.. edges.Where(e => Touches(e, focus) || HasLine(e, byKey))];
    }

    /// <summary>Whether an edge's pill shows: always when the drawing is uncluttered, else only on the focused node's edges.</summary>
    /// <param name="edge">The edge.</param>
    /// <param name="drawn">How many edges are drawn.</param>
    /// <param name="focus">The hovered or pinned node, or null.</param>
    /// <returns>True to show the pill.</returns>
    internal static bool ShowsPill(PlacedEdge edge, int drawn, string? focus) => Touches(edge, focus) || drawn <= PillLimit;

    /// <summary>Whether the focused node is an end of the edge.</summary>
    /// <param name="edge">The edge.</param>
    /// <param name="focus">The node, or null.</param>
    /// <returns>True when it is.</returns>
    internal static bool Touches(PlacedEdge edge, string? focus) =>
        focus is not null && (string.Equals(edge.From, focus, StringComparison.Ordinal) || string.Equals(edge.To, focus, StringComparison.Ordinal));

    /// <summary>
    /// Whether a node edge has a line a person can see with nothing hovered or pinned (issue 4618). Both ends must be drawn. A link between two columns is
    /// drawn only around the focus, and a link between two cards on one row runs centre to centre, so it lies under both cards. The canvas and the count
    /// line both ask here, so the count can't say more links than the map has lines. Hover does not change it: the count shows the resting state, so it
    /// doesn't flicker as the pointer moves.
    /// </summary>
    /// <param name="edge">The edge.</param>
    /// <param name="nodes">The placed nodes by key.</param>
    /// <returns>True when the edge is drawn at rest.</returns>
    internal static bool HasLine(PlacedEdge edge, IReadOnlyDictionary<string, PlacedNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(edge);
        ArgumentNullException.ThrowIfNull(nodes);
        return nodes.TryGetValue(edge.From, out var from) && nodes.TryGetValue(edge.To, out var to)
            && from.AreaIndex == to.AreaIndex && Math.Abs(edge.Y1 - edge.Y2) >= SameRow;
    }

    /// <summary>How many links of a geometry have a line at rest.</summary>
    /// <param name="geometry">The geometry drawn.</param>
    /// <returns>The node edges with a line, plus what each line between two tiles stands for.</returns>
    internal static int LinesDrawn(WholeMapGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var nodes = geometry.Nodes.ToDictionary(n => n.Key, StringComparer.Ordinal);
        return geometry.Edges.Count(e => HasLine(e, nodes)) + geometry.AreaEdges.Sum(e => e.Count);
    }
}
