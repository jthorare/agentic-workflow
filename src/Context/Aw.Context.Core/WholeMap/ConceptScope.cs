using Aw.Context.Core.Graph;

namespace Aw.Context.Core.WholeMap;

/// <summary>
/// The nodes one concept opens on the whole map: its members, then two levels below them, each level the nodes on the other end of an edge (either way, 'belongs-to' aside) from the level before. A
/// feature, record or decision found on the way is left out unless it is a member (those of other concepts have their own), and so is every concept node but the one opened. After those levels comes the product
/// structure under what was reached: the surfaces and actions that read or write a reached thing, then everything those, and the reached features, things and flows, point to forward through 'on', 'part-of',
/// 'step-of', 'reads', 'writes', 'depends-on' and 'moves-to' (never backwards, so a hub surface does not pull in its other actions), up to <see cref="ClosureCap"/> nodes. Code nodes are never added by it.
/// </summary>
internal static class ConceptScope
{
    private const int Levels = 2;

    // The most nodes the product-structure closure adds, in ordinal key order, so a thing written by hundreds of actions cannot turn a concept's map into the whole map.
    private const int ClosureCap = 200;

    // The most pages the 'expresses' roots add, in the Pages section's order (<see cref="PageOrder"/>), with their actions.
    private const int PageCap = 200;

    private static readonly HashSet<EdgeType> _forward = [EdgeType.On, EdgeType.PartOf, EdgeType.StepOf, EdgeType.Reads, EdgeType.Writes, EdgeType.DependsOn, EdgeType.MovesTo];

    /// <summary>The keys of the nodes <paramref name="concept"/> opens, the concept's own node first when the map has one.</summary>
    /// <param name="index">The graph's concepts.</param>
    /// <param name="edges">The graph's edges between known nodes.</param>
    /// <param name="concept">A concept key, or 'concept:other'.</param>
    /// <param name="rank">Each profile page's index by page id, or null to keep owner pages in node order.</param>
    /// <returns>The keys (ordinal), empty for a concept with no members and no node.</returns>
    internal static HashSet<string> Nodes(ConceptIndex index, IReadOnlyList<GraphEdge> edges, string concept, IReadOnlyDictionary<string, int>? rank = null)
    {
        var near = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var edge in edges.Where(e => e.Type != EdgeType.BelongsTo))
        {
            Link(near, edge.From.Value, edge.To.Value);
            Link(near, edge.To.Value, edge.From.Value);
        }

        var members = index.MembersOf(concept);
        var all = new HashSet<string>(members, StringComparer.Ordinal);
        var level = members;
        for (var depth = 0; depth < Levels; depth++)
        {
            level = [.. level.SelectMany(k => near.TryGetValue(k, out var others) ? others : []).Where(k => !ConceptIndex.IsMember(index.Known[k].Key.Kind) && index.Known[k].Key.Kind != NodeKind.Concept && all.Add(k))];
        }

        AddProductClosure(index, edges, all);
        AddExpressed(index, edges, concept, all, rank);

        if (index.Known.ContainsKey(concept))
        {
            _ = all.Add(concept);
        }

        return all;
    }

    /// <summary>The concept's pages in the Pages section's order, at most 200: the pages that express it and the pages of the actions that do.</summary>
    /// <param name="index">The map's concepts.</param>
    /// <param name="edges">The map's edges.</param>
    /// <param name="concept">The concept's key.</param>
    /// <param name="rank">Each profile page's index by page id, or null to keep owner pages in node order.</param>
    /// <returns>The page keys, owner-named first.</returns>
    internal static List<string> Pages(ConceptIndex index, IReadOnlyList<GraphEdge> edges, string concept, IReadOnlyDictionary<string, int>? rank = null)
    {
        var (sources, on) = Expressing(index, edges, concept);
        var pages = sources.Where(k => index.Known[k].Key.Kind == NodeKind.Surface).Concat(sources.Where(k => index.Known[k].Key.Kind == NodeKind.Action).SelectMany(k => on[k]))
            .Where(k => index.Known[k].Key.Kind == NodeKind.Surface).Distinct(StringComparer.Ordinal).Select(k => index.Known[k]);
        return [.. PageOrder.Of(pages, edges, rank).Take(PageCap)];
    }

    /// <summary>What the concept's Pages tab reads (#4643): the pages, every action on them, and the far ends their rows mark (code behind a page or action, concepts an action expresses, decisions on an action).</summary>
    /// <param name="index">The map's concepts.</param>
    /// <param name="edges">The map's edges.</param>
    /// <param name="concept">The concept's key.</param>
    /// <param name="rank">Each profile page's index by page id, or null to keep owner pages in node order.</param>
    /// <returns>The page keys in the section's order, the core keys (pages, their actions and the concept's own node) and every key to send.</returns>
    internal static (List<string> Pages, HashSet<string> Core, HashSet<string> All) PagesView(ConceptIndex index, IReadOnlyList<GraphEdge> edges, string concept, IReadOnlyDictionary<string, int>? rank = null)
    {
        var pages = Pages(index, edges, concept, rank);
        var core = pages.ToHashSet(StringComparer.Ordinal);
        foreach (var edge in edges.Where(e => e is { Type: EdgeType.On, From.Kind: NodeKind.Action } && core.Contains(e.To.Value)))
        {
            _ = core.Add(edge.From.Value);
        }

        var all = new HashSet<string>(core, StringComparer.Ordinal);
        foreach (var edge in edges.Where(e => IsFarEnd(e, core)))
        {
            _ = all.Add(core.Contains(edge.To.Value) ? edge.From.Value : edge.To.Value);
        }

        if (index.Known.ContainsKey(concept))
        {
            _ = core.Add(concept);
            _ = all.Add(concept);
        }

        return (pages, core, all);
    }

    // An edge a page or action row reads: code implementing one, a decision deciding an action, or an action expressing a concept.
    private static bool IsFarEnd(GraphEdge edge, HashSet<string> core) => edge.Type switch
    {
        EdgeType.Implements or EdgeType.Decides => core.Contains(edge.To.Value) && !core.Contains(edge.From.Value),
        EdgeType.Expresses => edge.From.Kind == NodeKind.Action && core.Contains(edge.From.Value) && !core.Contains(edge.To.Value),
        EdgeType.PartOf or EdgeType.On or EdgeType.MovesTo or EdgeType.Reads or EdgeType.Writes or EdgeType.DependsOn or EdgeType.StepOf
            or EdgeType.Tests or EdgeType.Mentions or EdgeType.Quotes or EdgeType.Supersedes or EdgeType.BelongsTo or EdgeType.Tags => false,
        _ => throw new ArgumentOutOfRangeException(nameof(edge), edge.Type, message: null),
    };

    // The nodes that express the concept, and each action's pages.
    private static (HashSet<string> Sources, ILookup<string, string> On) Expressing(ConceptIndex index, IReadOnlyList<GraphEdge> edges, string concept) =>
        (edges.Where(e => e.Type == EdgeType.Expresses && e.To.Value == concept && index.Known.ContainsKey(e.From.Value)).Select(e => e.From.Value).ToHashSet(StringComparer.Ordinal),
         edges.Where(e => e.Type == EdgeType.On && e.From.Kind == NodeKind.Action && index.Known.ContainsKey(e.To.Value)).ToLookup(e => e.From.Value, e => e.To.Value, StringComparer.Ordinal));

    // The second root set: the actions that express the concept and the pages they are on, then every action on a kept page; its own cap, so a big closure does not cut it.
    private static void AddExpressed(ConceptIndex index, IReadOnlyList<GraphEdge> edges, string concept, HashSet<string> all, IReadOnlyDictionary<string, int>? rank)
    {
        var (sources, on) = Expressing(index, edges, concept);
        if (sources.Count == 0)
        {
            return;
        }

        var kept = Pages(index, edges, concept, rank).ToHashSet(StringComparer.Ordinal);
        foreach (var page in kept)
        {
            _ = all.Add(page);
        }

        foreach (var action in sources.Where(k => index.Known[k].Key.Kind == NodeKind.Action && (!on[k].Any() || on[k].Any(kept.Contains))))
        {
            _ = all.Add(action);
        }
    }

    private static bool IsProduct(NodeKind kind) => kind is NodeKind.Surface or NodeKind.Action or NodeKind.Thing or NodeKind.Flow;

    private static void AddProductClosure(ConceptIndex index, IReadOnlyList<GraphEdge> edges, HashSet<string> all)
    {
        var room = ClosureCap;

        // One hop back from each reached thing to the surfaces and actions that read or write it.
        var touching = edges.Where(e => e.Type is EdgeType.Reads or EdgeType.Writes && e.From.Kind is NodeKind.Surface or NodeKind.Action && e.To.Kind == NodeKind.Thing && all.Contains(e.To.Value))
            .Select(e => e.From.Value).Distinct(StringComparer.Ordinal).Where(k => !all.Contains(k)).Order(StringComparer.Ordinal).ToList();
        var frontier = TakeUpTo(touching, all, ref room);

        // Then forward only, until nothing is added; a member feature is already in, a non-member one is never entered.
        var forward = edges.Where(e => _forward.Contains(e.Type) && IsProduct(e.To.Kind)).ToLookup(e => e.From.Value, e => e.To.Value, StringComparer.Ordinal);
        frontier.AddRange(all.Where(k => IsProduct(index.Known[k].Key.Kind)));
        while (frontier.Count > 0 && room > 0)
        {
            var next = frontier.Distinct(StringComparer.Ordinal).SelectMany(k => forward[k]).Distinct(StringComparer.Ordinal).Where(k => !all.Contains(k)).Order(StringComparer.Ordinal).ToList();
            frontier = TakeUpTo(next, all, ref room);
        }
    }

    private static List<string> TakeUpTo(List<string> sorted, HashSet<string> all, ref int room)
    {
        var taken = sorted.Take(room).ToList();
        taken.ForEach(k => all.Add(k));
        room -= taken.Count;
        return taken;
    }

    private static void Link(Dictionary<string, List<string>> near, string from, string to)
    {
        if (!near.TryGetValue(from, out var list))
        {
            near[from] = list = [];
        }

        list.Add(to);
    }
}
