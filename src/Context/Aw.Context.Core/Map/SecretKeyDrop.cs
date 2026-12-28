using Aw.Context.Core.Extract;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Overrides;
using Aw.Context.Core.Trust;

namespace Aw.Context.Core.Map;

/// <summary>
/// The map build's half of the secret screen (#4842), over the fields <see cref="MapKeyScreen"/> names. Text is stored and
/// answered raw, so none the scrubber would redact or block enters a draft. A node or edge with such a field of its own is
/// dropped, with every edge, alias and decision at a dropped node; a kept node or edge only loses the piece of evidence that
/// holds one, and stays when none is left, as a node without evidence does today. The build does not fail; <see cref="Count"/>
/// is the number of distinct values withheld, for the build report. The text is never kept anywhere but in memory.
/// </summary>
/// <param name="egress">The egress scrubber built from the profile's extra patterns.</param>
// why: internal so only the map build can drop nodes; BuildMapService in Features uses it through InternalsVisibleTo, and MA0182 only looks inside this assembly
#pragma warning disable MA0182
internal sealed class SecretKeyDrop(IEgressScrubber egress)
{
    private readonly HashSet<string> _withheld = new(StringComparer.Ordinal);
    private readonly HashSet<string> _gone = new(StringComparer.Ordinal);

    /// <summary>How many distinct values were withheld so far.</summary>
    public int Count => _withheld.Count;

    /// <summary>Screens an extraction.</summary>
    /// <param name="found">The extraction.</param>
    /// <returns>The extraction without the secrets (the same instance when there were none).</returns>
    public ExtractedMap Found(ExtractedMap found)
    {
        // why: a label read from the sources is not the owner's text, and source text is scrubbed before it is stored (spec, "Stored text")
        foreach (var node in found.Nodes.Where(n => Holds([("label", n.Label)])))
        {
            _ = _gone.Add(node.Key.Value);
        }

        var kept = Graph(new GraphSnapshot(found.Nodes, found.Edges, [], []));
        return ReferenceEquals(kept.Nodes, found.Nodes) && ReferenceEquals(kept.Edges, found.Edges) ? found : new ExtractedMap(kept.Nodes, kept.Edges);
    }

    /// <summary>Screens a graph.</summary>
    /// <param name="graph">The graph.</param>
    /// <returns>The graph without the secrets (each list is the same instance when it had none).</returns>
    public GraphSnapshot Graph(GraphSnapshot graph)
    {
        var decisions = Same(graph.Decisions, [.. graph.Decisions.Where(Keeps)]);
        var nodes = Same(graph.Nodes, [.. graph.Nodes.Where(Keeps).Select(Cleaned)]);
        var edges = Same(graph.Edges, [.. graph.Edges.Where(Keeps).Select(Cleaned)]);
        var aliases = Same(graph.Aliases, [.. graph.Aliases.Where(a => !IsGone(a.Alias.Value) && !IsGone(a.Target.Value))]);
        return new GraphSnapshot(nodes, edges, aliases, decisions);
    }

    /// <summary>Drops the override rows about a dropped node, or holding a secret anywhere.</summary>
    /// <param name="overrides">The rows.</param>
    /// <returns>The rows that remain.</returns>
    public IReadOnlyList<MapOverride> Overrides(IReadOnlyList<MapOverride> overrides) => [.. overrides.Where(Keeps)];

    private static IReadOnlyList<T> Same<T>(IReadOnlyList<T> original, List<T> kept)
        where T : class
        => kept.SequenceEqual(original, ReferenceEqualityComparer.Instance) ? original : kept;

    private bool Keeps(DecisionRow decision)
    {
        if (!Holds([("record", $"record:{decision.Record.Value}")]))
        {
            return true;
        }

        _ = _gone.Add(decision.ToKey().Value);
        return false;
    }

    private bool Keeps(GraphNode node)
    {
        if (!_gone.Contains(node.Key.Value) && !Holds(MapKeyScreen.Fields(node)))
        {
            return true;
        }

        _ = _gone.Add(node.Key.Value);
        return false;
    }

    private bool Keeps(GraphEdge edge) => !Holds(MapKeyScreen.Fields(edge)) && !IsGone(edge.From.Value) && !IsGone(edge.To.Value);

    private bool Keeps(MapOverride row) =>
        !IsGone(row.Target.Value) && (row.Other is not { } other || !IsGone(other.Value)) && !Holds(MapKeyScreen.Fields(row))
        && (row.Proposal is not { } proposal || (!Holds(MapKeyScreen.Fields(proposal)) && ReferenceEquals(Clean(proposal.Evidence), proposal.Evidence)));

    private GraphNode Cleaned(GraphNode node)
    {
        var evidence = Clean(node.Evidence);
        var cleaned = ReferenceEquals(evidence, node.Evidence) ? node : node with { Evidence = evidence };
        List<string> named = [.. MapKeyScreen.NamedSecrets(egress, node.Attributes)];
        if (named.Count == 0)
        {
            return cleaned;
        }

        // why: the name may be the only sign, so the node stays and loses its attributes, not the owner's whole entry
        _withheld.UnionWith(named);
        return cleaned with { Attributes = null };
    }

    private GraphEdge Cleaned(GraphEdge edge) =>
        Clean(edge.Evidence) is var evidence && ReferenceEquals(evidence, edge.Evidence) ? edge : edge with { Evidence = evidence };

    private IReadOnlyList<EvidenceRef>? Clean(IReadOnlyList<EvidenceRef>? evidence)
    {
        if (evidence is null)
        {
            return null;
        }

        List<EvidenceRef> kept = [.. evidence.Where(e => !Holds(MapKeyScreen.Fields(e)))];
        return kept.Count == evidence.Count ? evidence : kept.Count == 0 ? null : kept;
    }

    private bool IsGone(string key) => _gone.Contains(key) || Holds([("key", key)]);

    private bool Holds(IEnumerable<(string Field, string? Text)> fields)
    {
        var holds = false;
        foreach (var (_, text) in fields)
        {
            if (text is not null && MapKeyScreen.Hit(egress, text) is not null)
            {
                _ = _withheld.Add(text);
                holds = true;
            }
        }

        return holds;
    }
}
