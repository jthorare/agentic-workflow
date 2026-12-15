using Aw.Context.Core.Graph;
using Aw.Context.Core.Results;

namespace Aw.Context.Core.Linking;

public static partial class RulesLinker
{
    // One sequential decision pass, one immutable map. Build each lookup on first use inside
    // its rule so a regex timeout still skips only that rule and the next record can retry.
    internal sealed class LinkIndex(GraphSnapshot graph)
    {
        internal Dictionary<string, GraphNode> Files => field ??= graph.Nodes.Where(n => n.Key.Kind == NodeKind.Code).ToDictionary(n => n.Key.Value, StringComparer.Ordinal);

        internal ILookup<string, GraphEdge> Implemented => field ??= graph.Edges.Where(e => e.Type == EdgeType.Implements && e.Provenance != Provenance.Model).ToLookup(e => e.From.Value, StringComparer.Ordinal);

        internal ILookup<string, GraphNode> Labels => field ??= graph.Nodes.Where(n => n.Key.Kind is not (NodeKind.Record or NodeKind.Decision)).ToLookup(n => n.Label.Trim(), StringComparer.OrdinalIgnoreCase);

        internal Dictionary<string, SortedSet<string>> Tokens => field ??= Identifiers(graph);

        internal Dictionary<string, SortedSet<string>> Names => field ??= Phrases(graph);

        internal string[] OrderedNames => field ??= [.. Names.Keys.OrderByDescending(p => p.Length).ThenBy(p => p, StringComparer.Ordinal)];

        internal Dictionary<string, NodeKey> Concepts => field ??= graph.Nodes.Where(n => n.Key.Kind == NodeKind.Concept).ToDictionary(n => n.Key.Value, n => n.Key, StringComparer.Ordinal);
    }
}
