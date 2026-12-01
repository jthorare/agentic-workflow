using Aw.Context.Core.Graph;

namespace Aw.Context.Core.WholeMap;

/// <summary>
/// The rules of <see cref="MapAreas"/> over one graph. The area-features are the roots of the part-of chains (the smallest parent at each step, the smallest key on a cycle), made deeper when
/// one would hold more than half the nodes or more than the area cap, or when there are fewer than 3 (at most two passes, each replacing a feature by its child features; the replaced feature
/// and what reaches only it are unassigned). A feature's area is the area-feature at or above it; every other node
/// takes the area most of the nodes it points at (or that point at it) are in, one vote per edge, ties to the smallest key, the other areas it reaches in 'also in' (at most five).
/// An area no vote reaches is the unassigned group, and unassigned votes count for nothing. Concept nodes (and the edges to them) are left out: they are a band of their own, never an area. So are tag features (<see cref="TagFeatures"/>): they take the area most of the files they tag are in, after the areas are settled.
/// </summary>
internal sealed class AreaAssigner
{
    private const int AlsoInCap = 5;
    private readonly Dictionary<string, NodeKind> _kinds;
    private readonly Dictionary<string, List<GraphEdge>> _out = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<GraphEdge>> _in = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NodeArea> _areas = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _parents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _chains = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _roots = new(StringComparer.Ordinal);
    private readonly int _areaCap;
    private readonly Dictionary<string, List<string>> _tagged = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _conceptMembers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _expresses = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pages = new(StringComparer.Ordinal);

    internal AreaAssigner(GraphSnapshot graph, int areaCap)
    {
        _areaCap = areaCap;
        var tags = TagFeatures.Of(graph);
        _kinds = graph.Nodes.Where(n => n.Key.Kind != NodeKind.Concept && !tags.Contains(n.Key.Value)).GroupBy(n => n.Key.Value, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Key.Kind, StringComparer.Ordinal);
        foreach (var edge in graph.Edges.Where(e => _kinds.ContainsKey(e.From.Value) && _kinds.ContainsKey(e.To.Value)))
        {
            Add(_out, edge.From.Value, edge);
            Add(_in, edge.To.Value, edge);
        }

        foreach (var edge in graph.Edges.Where(e => e.Type == EdgeType.Tags && tags.Contains(e.To.Value) && _kinds.ContainsKey(e.From.Value)))
        {
            Add(_tagged, edge.To.Value, edge.From.Value);
        }

        IndexConcepts(graph);

        foreach (var feature in Keys(NodeKind.Feature))
        {
            _parents[feature] = [.. Targets(feature, EdgeType.PartOf).Where(t => _kinds[t] == NodeKind.Feature).Order(StringComparer.Ordinal)];
        }

        foreach (var feature in _parents.Keys)
        {
            (_chains[feature], _roots[feature]) = Chain(feature);
        }
    }

    // What the page rule reads: each source's 'expresses' concepts, each concept's members, and which surfaces are pages.
    private void IndexConcepts(GraphSnapshot graph)
    {
        foreach (var edge in graph.Edges.Where(e => e.To.Kind == NodeKind.Concept && _kinds.ContainsKey(e.From.Value)))
        {
            if (edge.Type == EdgeType.Expresses)
            {
                Add(_expresses, edge.From.Value, edge.To.Value);
            }
            else if (edge.Type == EdgeType.BelongsTo)
            {
                Add(_conceptMembers, edge.To.Value, edge.From.Value);
            }
        }

        var components = PageKinds.ComponentImplemented(graph.Edges);
        foreach (var node in graph.Nodes.Where(n => _kinds.ContainsKey(n.Key.Value) && PageKinds.IsPageIn(n, components)))
        {
            _ = _pages.Add(node.Key.Value);
        }
    }

    internal AreaIndex Run()
    {
        var set = _roots.Values.ToHashSet(StringComparer.Ordinal);
        for (var pass = 0; pass < 2; pass++)
        {
            Assemble(set);
            if (Deeper(set) is not { } next)
            {
                break;
            }

            set = next;
        }

        Assemble(set);
        foreach (var key in _kinds.Keys.Where(k => !_areas.ContainsKey(k)))
        {
            _areas[key] = new NodeArea(AreaIndex.UnassignedKey, []);
        }

        foreach (var (tag, files) in _tagged.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            _areas[tag] = Tally(files) ?? new NodeArea(AreaIndex.UnassignedKey, []);
        }

        return new AreaIndex(_areas);
    }

    private void Assemble(HashSet<string> areaFeatures)
    {
        _areas.Clear();
        AssignFeatures(areaFeatures);
        Vote(NodeKind.Surface, key => Targets(key, EdgeType.PartOf));
        AssignPages();
        Vote(NodeKind.Action, key => Targets(key, EdgeType.On));
        Vote(NodeKind.Flow, key => Sources(key, EdgeType.StepOf));
        Vote(NodeKind.Thing, key => Sources(key, EdgeType.Reads, EdgeType.Writes, EdgeType.Provides, EdgeType.Uses));
        Vote(NodeKind.Code, key => Targets(key, EdgeType.Implements, EdgeType.Tests));
        AssignIntent();
    }

    // The next set of area-features: each one holding over half the nodes or over the cap is replaced by its child features, and so is the largest when there are fewer than 3; null when nothing can be.
    private HashSet<string>? Deeper(HashSet<string> set)
    {
        var counted = _areas.Values.GroupBy(v => v.Area, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var sizes = set.ToDictionary(a => a, a => counted.GetValueOrDefault(a), StringComparer.Ordinal);
        var childrenOf = ChildrenByParent();
        var children = set.ToDictionary(a => a, a => childrenOf.GetValueOrDefault(a) ?? [], StringComparer.Ordinal);
        var replaced = set.Where(a => children[a].Count > 0 && (sizes[a] * 2 > _kinds.Count || sizes[a] > _areaCap)).ToHashSet(StringComparer.Ordinal);
        if (replaced.Count == 0 && set.Count < 3)
        {
            var largest = set.Where(a => children[a].Count > 0).OrderByDescending(a => sizes[a]).ThenBy(a => a, StringComparer.Ordinal).FirstOrDefault();
            if (largest is not null)
            {
                _ = replaced.Add(largest);
            }
        }

        return replaced.Count == 0 ? null : [.. set.Except(replaced, StringComparer.Ordinal), .. replaced.SelectMany(a => children[a])];
    }

    // Each feature under its smallest parent, in one pass over the parents, not one pass per area-feature: with no part-of edges every feature is its own area (#4363).
    private Dictionary<string, List<string>> ChildrenByParent() =>
        _parents.Where(p => p.Value.Count > 0 && p.Value[0] != p.Key).GroupBy(p => p.Value[0], StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(p => p.Key).ToList(), StringComparer.Ordinal);

    private static void Add(Dictionary<string, List<string>> index, string key, string value)
    {
        if (!index.TryGetValue(key, out var list))
        {
            index[key] = list = [];
        }

        list.Add(value);
    }

    private static void Add(Dictionary<string, List<GraphEdge>> index, string key, GraphEdge edge)
    {
        if (!index.TryGetValue(key, out var list))
        {
            index[key] = list = [];
        }

        list.Add(edge);
    }

    private IEnumerable<string> Targets(string key, params EdgeType[] types) =>
        _out.TryGetValue(key, out var edges) ? edges.Where(e => types.Contains(e.Type)).Select(e => e.To.Value) : [];

    private IEnumerable<string> Sources(string key, params EdgeType[] types) =>
        _in.TryGetValue(key, out var edges) ? edges.Where(e => types.Contains(e.Type)).Select(e => e.From.Value) : [];

    private IEnumerable<string> Keys(NodeKind kind) => _kinds.Where(p => p.Value == kind).Select(p => p.Key).Order(StringComparer.Ordinal);

    // The chain of a feature up through the smallest parents (itself first) and its root: the last one, or the smallest key on the cycle the chain meets.
    private (List<string> Chain, string Root) Chain(string start)
    {
        var path = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = start;
        while (seen.Add(current))
        {
            path.Add(current);
            if (_parents[current].Count == 0)
            {
                return (path, current);
            }

            current = _parents[current][0];
        }

        return (path, path.Skip(path.IndexOf(current)).Order(StringComparer.Ordinal).First());
    }

    private string? Reach(string feature, HashSet<string> areaFeatures) => _chains[feature].Find(areaFeatures.Contains);

    private void AssignFeatures(HashSet<string> areaFeatures)
    {
        foreach (var (feature, above) in _parents)
        {
            if (Reach(feature, areaFeatures) is not { } area)
            {
                continue;
            }

            var others = above.Skip(1).Select(p => Reach(p, areaFeatures)).OfType<string>().Where(r => r != area).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(AlsoInCap);
            _areas[feature] = new NodeArea(area, [.. others]);
        }
    }

    private void Vote(NodeKind kind, Func<string, IEnumerable<string>> reaches)
    {
        foreach (var key in Keys(kind))
        {
            if (Tally(reaches(key)) is { } area)
            {
                _areas[key] = area;
            }
        }
    }

    // A page with no 'part-of' takes the area of its first concept: its own 'expresses', else its first linked action's. With neither it stays unassigned (pages spec §3.4).
    private void AssignPages()
    {
        foreach (var page in _pages.Where(p => !_areas.ContainsKey(p)).Order(StringComparer.Ordinal))
        {
            var concepts = ConceptsExpressedBy(page);
            if (concepts.Count == 0)
            {
                concepts = [.. Sources(page, EdgeType.On).Order(StringComparer.Ordinal).Select(ConceptsExpressedBy).FirstOrDefault(c => c.Count > 0) ?? []];
            }

            if (concepts.Count > 0 && Tally(_conceptMembers.GetValueOrDefault(concepts[0]) ?? []) is { } area)
            {
                _areas[page] = area;
            }
        }
    }

    private List<string> ConceptsExpressedBy(string key) => [.. (_expresses.GetValueOrDefault(key) ?? []).Order(StringComparer.Ordinal)];

    // Decisions and records lean on each other and on code, so they settle in passes: each pass reads only what earlier passes settled.
    private void AssignIntent()
    {
        var pending = Keys(NodeKind.Decision).Concat(Keys(NodeKind.Record)).ToList();
        while (pending.Count > 0)
        {
            var settled = new List<(string Key, NodeArea Area)>();
            foreach (var key in pending)
            {
                if (Tally(IntentReaches(key)) is { } area)
                {
                    settled.Add((key, area));
                }
            }

            if (settled.Count == 0)
            {
                return;
            }

            foreach (var (key, area) in settled)
            {
                _areas[key] = area;
            }

            pending = [.. pending.Where(k => !_areas.ContainsKey(k))];
        }
    }

    private IEnumerable<string> IntentReaches(string key)
    {
        if (_kinds[key] == NodeKind.Record)
        {
            return Targets(key, EdgeType.Mentions);
        }

        var decided = Targets(key, EdgeType.Decides).ToList();
        return decided.Exists(HasArea) ? decided : Targets(key, EdgeType.Quotes);
    }

    private bool HasArea(string key) => _areas.TryGetValue(key, out var area) && area.Area != AreaIndex.UnassignedKey;

    private NodeArea? Tally(IEnumerable<string> reached)
    {
        var votes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in reached.Where(HasArea))
        {
            var area = _areas[key].Area;
            votes[area] = votes.GetValueOrDefault(area) + 1;
        }

        if (votes.Count == 0)
        {
            return null;
        }

        var ranked = votes.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key).ToList();
        return new NodeArea(ranked[0], [.. ranked.Skip(1).Take(AlsoInCap)]);
    }
}
