using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Core.Graph.Diff;

/// <summary>
/// What changes from one revision of a workflow to another: the steps added, removed and changed, and the edges added and removed.
/// A step is the same step when its id is the same. An edge is the same edge when its source, output and target are the same.
/// </summary>
/// <param name="NodesAdded">Steps only the newer revision has, in its order.</param>
/// <param name="NodesRemoved">Steps only the older revision has, in its order.</param>
/// <param name="NodesChanged">Steps both have whose kind, title, failure rule or settings differ, in the newer revision's order.</param>
/// <param name="EdgesAdded">Edges only the newer revision has.</param>
/// <param name="EdgesRemoved">Edges only the older revision has.</param>
public sealed record WorkflowRevisionDiff(
    IReadOnlyList<DiffNode> NodesAdded,
    IReadOnlyList<DiffNode> NodesRemoved,
    IReadOnlyList<DiffNodeChange> NodesChanged,
    IReadOnlyList<GraphEdge> EdgesAdded,
    IReadOnlyList<GraphEdge> EdgesRemoved)
{
    /// <summary>True when the two revisions have the same steps, settings and edges. Not part of the JSON: a reader sees five empty lists.</summary>
    [JsonIgnore]
    public bool IsEmpty => NodesAdded.Count == 0 && NodesRemoved.Count == 0 && NodesChanged.Count == 0 && EdgesAdded.Count == 0 && EdgesRemoved.Count == 0;

    /// <summary>Compares two graphs.</summary>
    /// <param name="older">The graph before.</param>
    /// <param name="newer">The graph after.</param>
    /// <param name="catalog">The blocks, for each kind's title and each setting's caption.</param>
    /// <returns>What changes from <paramref name="older"/> to <paramref name="newer"/>.</returns>
    public static WorkflowRevisionDiff Between(GraphSpec older, GraphSpec newer, IGraphBlockCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(older);
        ArgumentNullException.ThrowIfNull(newer);
        ArgumentNullException.ThrowIfNull(catalog);
        var kinds = new DiffKinds(catalog);
        return new WorkflowRevisionDiff(Missing(newer.Nodes, older.Nodes, kinds), Missing(older.Nodes, newer.Nodes, kinds), NodeFieldDiff.Changes(older.Nodes, newer.Nodes, kinds), Missing(newer.Edges, older.Edges), Missing(older.Edges, newer.Edges));
    }

    // the steps of 'source' whose id 'other' lacks, in source's order
    private static List<DiffNode> Missing(IReadOnlyList<GraphNode> source, IReadOnlyList<GraphNode> other, DiffKinds kinds)
    {
        var known = other.Select(static n => n.Id.Value).ToHashSet(StringComparer.Ordinal);
        return [.. source.Where(n => !known.Contains(n.Id.Value)).Select(n => new DiffNode(n.Id, kinds.Of(n.Type), n.Title))];
    }

    // the edges of 'source' that 'other' lacks: the same source, output and target make the same edge
    private static List<GraphEdge> Missing(IReadOnlyList<GraphEdge> source, IReadOnlyList<GraphEdge> other)
    {
        var known = other.ToHashSet();
        return [.. source.Where(e => !known.Contains(e))];
    }
}
