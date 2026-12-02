using Aw.Context.Core.Extract;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Overrides;
using Aw.Context.Core.Trust;

namespace Aw.Context.Core.Map;

/// <summary>
/// The map build's half of the key scrub (#4842). A key is stored and answered raw, so a node whose key the scrubber would
/// redact or block never enters a draft: <see cref="Graph"/> and <see cref="Found"/> drop the node with every edge, alias and
/// decision that names it, and <see cref="Overrides"/> drops the rows about it. The build does not fail; <see cref="Count"/>
/// is the number of distinct keys dropped, for the build report. The key text is never kept anywhere but the in-memory set
/// that decides the filter.
/// </summary>
/// <param name="egress">The egress scrubber built from the profile's extra patterns.</param>
// why: internal so only the map build can drop nodes; BuildMapService in Features uses it through InternalsVisibleTo, and MA0182 only looks inside this assembly
#pragma warning disable MA0182
internal sealed class SecretKeyDrop(IEgressScrubber egress)
{
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    /// <summary>How many distinct node keys were dropped so far.</summary>
    public int Count => _keys.Count;

    /// <summary>Drops the secret-shaped nodes of an extraction, and the edges at them.</summary>
    /// <param name="found">The extraction.</param>
    /// <returns>The extraction without them (the same instance when nothing was dropped).</returns>
    public ExtractedMap Found(ExtractedMap found)
    {
        var kept = Graph(new GraphSnapshot(found.Nodes, found.Edges, [], []));
        return ReferenceEquals(kept.Nodes, found.Nodes) && ReferenceEquals(kept.Edges, found.Edges) ? found : new ExtractedMap(kept.Nodes, kept.Edges);
    }

    /// <summary>Drops the secret-shaped nodes of a graph, with every edge, alias and decision that names one.</summary>
    /// <param name="graph">The graph.</param>
    /// <returns>The graph without them (the same instance when nothing was dropped).</returns>
    public GraphSnapshot Graph(GraphSnapshot graph)
    {
        var gone = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in graph.Nodes.Where(n => MapKeyScreen.IsSecretShaped(egress, n.Key.Value)))
        {
            _ = gone.Add(node.Key.Value);
            _ = _keys.Add(node.Key.Value);
        }

        var decisions = graph.Decisions.Where(d => IsGone(gone, $"record:{d.Record.Value}")).ToList();
        if (gone.Count == 0 && decisions.Count == 0)
        {
            return graph;
        }

        foreach (var decision in decisions)
        {
            _ = gone.Add(decision.ToKey().Value);
        }

        return new GraphSnapshot(
            [.. graph.Nodes.Where(n => !gone.Contains(n.Key.Value))],
            [.. graph.Edges.Where(e => !gone.Contains(e.From.Value) && !gone.Contains(e.To.Value))],
            [.. graph.Aliases.Where(a => !IsGone(gone, a.Alias.Value) && !IsGone(gone, a.Target.Value))],
            [.. graph.Decisions.Where(d => !decisions.Contains(d))]);
    }

    /// <summary>Drops the override rows whose target or other end is a dropped or secret-shaped key.</summary>
    /// <param name="overrides">The rows.</param>
    /// <returns>The rows that remain.</returns>
    public IReadOnlyList<MapOverride> Overrides(IReadOnlyList<MapOverride> overrides) =>
        [.. overrides.Where(o => !IsGone(_keys, o.Target.Value) && (o.Other is null || !IsGone(_keys, o.Other.Value.Value)))];

    private bool IsGone(HashSet<string> gone, string key) => gone.Contains(key) || MapKeyScreen.IsSecretShaped(egress, key);
}
