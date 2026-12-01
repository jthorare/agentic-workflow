using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Results;
using Aw.Kernel;

namespace Aw.Context.Core.WholeMap;

/// <summary>
/// Builds the whole-map answer from a graph and its areas (Part D, §2.1). Pure apart from the text policy it writes labels with. Concept nodes are a band of their own: no area lists them,
/// no area edge reaches them and no area counts them, but the counts and the node list hold them.
/// </summary>
public static class WholeMapBuilder
{
    // The most pages the pages-in-no-concept read lists (the same cap as a concept's drill).
    private const int PageCap = 200;

    private const string OverBudget = "over-budget";

    // The Map tab's bands and how many of the WholeMapRules.ConceptMapCap each may take first.
    private const int WhyBand = 0;
    private const int ProductBand = 1;
    private const int CodeBand = 2;

    private static readonly string[] _tabs = ["code", "feature", "record"];

    // How many of the cap each band may take first.
    private static readonly (int Band, int Quota)[] _quotas = [(WhyBand, 10), (ProductBand, 20), (CodeBand, 10)];

    /// <summary>The answer for one graph.</summary>
    /// <param name="ask">The map version, the detail, the area to open and the keys to place.</param>
    /// <param name="graph">The graph the caller may see.</param>
    /// <param name="areas">Its areas.</param>
    /// <param name="rules">The limits.</param>
    /// <param name="text">The caller's text policy.</param>
    /// <returns>The view, or SND-CONTEXT-200 when the area to open is not in the map.</returns>
    public static Result<WholeMapView> Build(WholeMapAsk ask, GraphSnapshot graph, AreaIndex areas, WholeMapRules rules, MapText text)
    {
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(areas);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(text);
        var known = graph.Nodes.GroupBy(n => n.Key.Value, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var edges = graph.Edges.Where(e => known.ContainsKey(e.From.Value) && known.ContainsKey(e.To.Value)).ToList();
        var concepts = ConceptIndex.Of(known, edges);
        var pagesOut = PagesInNoConcept.Of(graph, ask.PageRank);
        var overview = Overview(ask, (known, edges), (areas, concepts), (rules, text)) with { PagesInNoConcept = pagesOut.Count };
        if (ask.PagesInNoConcept)
        {
            return OpenedPages(pagesOut, overview, (known, edges), (areas, text, ask.RepoOf));
        }

        if (ask.Area is not null || ask.Concept is not null)
        {
            return OpenedByAsk(ask, overview, (known, edges), (areas, concepts, rules, text));
        }

        if (ask.Detail == WholeMapDetail.Areas)
        {
            return overview;
        }

        return known.Count > rules.NodeBudget
            ? overview with { Fallback = OverBudget }
            : overview with { Detail = WholeMapDetail.Nodes, Nodes = Nodes(known.Values, areas, text, ask.RepoOf), Edges = Edges(edges) };
    }

    // An area, a concept, or a concept's member list, whichever the ask names.
    private static Result<WholeMapView> OpenedByAsk(WholeMapAsk ask, WholeMapView overview, (Dictionary<string, GraphNode> Known, List<GraphEdge> Edges) graph, (AreaIndex Areas, ConceptIndex Concepts, WholeMapRules Rules, MapText Text) map)
    {
        if (ask.Area is not null)
        {
            if (ask.Concept is not null && !map.Concepts.Has(ask.Concept))
            {
                return UnknownConcept();
            }

            var scope = ask.Concept is null ? null : ConceptScope.Nodes(map.Concepts, graph.Edges, ask.Concept, ask.PageRank);
            return Opened(ask.Area, scope, overview, graph, (map.Areas, map.Rules, map.Text, ask.RepoOf, ask.Page));
        }

        if (ask.ConceptTab == WholeMapAsk.MapTab)
        {
            return OpenedConceptMap(ask, overview, (map.Concepts, graph.Edges), (map.Areas, map.Text));
        }

        return ask.ConceptTab is not null
            ? OpenedConceptList(ask, overview, (map.Concepts, graph.Edges), (map.Areas, map.Text))
            : OpenedConcept((ask.Concept ?? string.Empty, ask.PageRank), overview, (map.Concepts, graph.Edges), (map.Areas, map.Rules, map.Text, ask.RepoOf));
    }

    private static WholeMapView Overview(WholeMapAsk ask, (Dictionary<string, GraphNode> Known, List<GraphEdge> Edges) graph, (AreaIndex Areas, ConceptIndex Concepts) map, (WholeMapRules Rules, MapText Text) how)
    {
        var (listed, truncated) = ListAreas(graph.Known, map.Areas, how.Text);
        var basis = ask.Basis;
        var listedKeys = listed.Select(a => a.Key).ToHashSet(StringComparer.Ordinal);
        return new WholeMapView(1, basis.MapVersion, basis.Draft, basis.AsOf, basis.Repo, WholeMapDetail.Areas, Counts(graph.Known.Values, graph.Edges.Count), listed, AreaEdges(graph.Edges, map.Areas, listedKeys), truncated)
        {
            MapCommit = basis.MapCommit,
            Located = Located(ask.Locate, map, how.Text),
            Repos = ask.Repos,
        };
    }

    // One area on its own: one page of its nodes, most linked first (see Paged), and the edges among them. With a concept's scope, only the area's nodes that scope holds.
    private static Result<WholeMapView> Opened(string key, HashSet<string>? scope, WholeMapView overview, (Dictionary<string, GraphNode> Known, List<GraphEdge> Edges) graph, (AreaIndex Areas, WholeMapRules Rules, MapText Text, IReadOnlyDictionary<string, string?>? RepoOf, int Page) how)
    {
        var members = graph.Known.Values.Where(n => n.Key.Kind != NodeKind.Concept && how.Areas.ByNode[n.Key.Value].Area == key && (scope is null || scope.Contains(n.Key.Value))).ToList();
        if (members.Count == 0)
        {
            return ContextErrors.AreaUnknown.With(scope is null
                ? "that area isn't in this map (fix: read the areas from 'context map whole' first, and name one of their keys)"
                : "that area holds nothing of this concept (fix: open the concept, and name one of the areas its nodes are in)");
        }

        var memberKeys = members.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        var inside = graph.Edges.Where(e => memberKeys.Contains(e.From.Value) && memberKeys.Contains(e.To.Value)).ToList();
        var (shown, page, pages) = Paged(members, inside, how.Page);
        var shownKeys = shown.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        return overview with
        {
            Detail = WholeMapDetail.Nodes,
            Nodes = Ranked(shown, how.Areas, how.Text, how.RepoOf),
            Edges = Edges([.. inside.Where(e => shownKeys.Contains(e.From.Value) && shownKeys.Contains(e.To.Value))]),
            Area = new WholeMapAreaInfo(key, Truncated: page < pages, Counts(members, inside.Count)) { Page = page, Pages = pages },
            Counts = scope is null ? overview.Counts : Counts(members, inside.Count),
        };
    }

    // The members ranked (most links among them first, then kind and key) and cut to one page of WholeMapRules.AreaPageSize; a page past the last is the last.
    private static (List<GraphNode> Shown, int Page, int Pages) Paged(List<GraphNode> members, List<GraphEdge> inside, int asked)
    {
        var ranked = RankByLinks(members, inside);
        var pages = Math.Max(1, (ranked.Count + WholeMapRules.AreaPageSize - 1) / WholeMapRules.AreaPageSize);
        var page = Math.Clamp(asked, 1, pages);
        return ([.. ranked.Skip((page - 1) * WholeMapRules.AreaPageSize).Take(WholeMapRules.AreaPageSize)], page, pages);
    }

    // The members ranked: most links among them first (the edges in <paramref name="inside"/>), then kind and key.
    private static List<GraphNode> RankByLinks(List<GraphNode> members, List<GraphEdge> inside)
    {
        var links = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var e in inside)
        {
            links[e.From.Value] = links.GetValueOrDefault(e.From.Value) + 1;
            links[e.To.Value] = links.GetValueOrDefault(e.To.Value) + 1;
        }

        return [.. members.OrderByDescending(n => links.GetValueOrDefault(n.Key.Value)).ThenBy(n => n.Key.Kind).ThenBy(n => n.Key.Value, StringComparer.Ordinal)];
    }

    // One concept on its own: its members and what lies two levels below them (see ConceptScope), in band, kind and key order, and the edges among them. Nothing is cut.
    private static Result<WholeMapView> OpenedConcept((string Key, IReadOnlyDictionary<string, int> Rank) concept, WholeMapView overview, (ConceptIndex Concepts, List<GraphEdge> Edges) graph, (AreaIndex Areas, WholeMapRules Rules, MapText Text, IReadOnlyDictionary<string, string?>? RepoOf) how)
    {
        var key = concept.Key;
        if (!graph.Concepts.Has(key))
        {
            return UnknownConcept();
        }

        var scoped = ConceptScope.Nodes(graph.Concepts, graph.Edges, key, concept.Rank);
        var shown = scoped.Select(k => graph.Concepts.Known[k]).OrderBy(n => n.Key.Kind == NodeKind.Concept ? 0 : 1).ThenBy(n => n.Key.Kind).ThenBy(n => n.Key.Value, StringComparer.Ordinal).ToList();
        var shownKeys = shown.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        var inside = graph.Edges.Where(e => shownKeys.Contains(e.From.Value) && shownKeys.Contains(e.To.Value)).ToList();
        var (listed, _) = ListAreas(graph.Concepts.Known, how.Areas, how.Text, shown);
        var listedKeys = listed.Select(a => a.Key).ToHashSet(StringComparer.Ordinal);
        return overview with
        {
            Detail = WholeMapDetail.Nodes,
            Nodes = Nodes(shown, how.Areas, how.Text, how.RepoOf),
            Edges = Edges(inside),
            Counts = Counts(shown, inside.Count),
            Areas = listed,
            AreaEdges = AreaEdges(inside, how.Areas, listedKeys),
            Pages = ConceptScope.Pages(graph.Concepts, graph.Edges, key, concept.Rank),
        };
    }

    // One tab of a concept's member list (#3674): the members and the code their features are implemented by, ranked (most links among the list first, then kind and key), one page of 50.
    // The tab counts always cover the whole concept, so the card's count and the list agree. Every tab and page also names the concept's pages (#4274), so the app can count them on
    // its Pages tab; their nodes come with the concept's own map, which that tab reads.
    private static Result<WholeMapView> OpenedConceptList(WholeMapAsk ask, WholeMapView overview, (ConceptIndex Concepts, List<GraphEdge> Edges) graph, (AreaIndex Areas, MapText Text) how)
    {
        var key = ask.Concept ?? string.Empty;
        if (!graph.Concepts.Has(key))
        {
            return UnknownConcept();
        }

        var members = graph.Concepts.MembersOf(key);
        var items = members.Concat(graph.Concepts.SortedCodeKeysOf(members)).Distinct(StringComparer.Ordinal).Select(k => graph.Concepts.Known[k]).ToList();
        var tab = TabName(ask.ConceptTab);
        var mine = items.Where(n => TabOf(n.Key.Kind) == tab || tab == "all").ToList();
        var mineKeys = mine.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        var inside = graph.Edges.Where(e => mineKeys.Contains(e.From.Value) && mineKeys.Contains(e.To.Value)).ToList();
        var (shown, page, pages) = Paged(mine, inside, ask.Page);
        var shownKeys = shown.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        var list = ConceptListOf(items, (tab, page, pages), mine.Count);
        return overview with
        {
            Detail = WholeMapDetail.Nodes,
            Nodes = Ranked(shown, how.Areas, how.Text, ask.RepoOf),
            Edges = Edges([.. inside.Where(e => shownKeys.Contains(e.From.Value) && shownKeys.Contains(e.To.Value))]),
            Counts = Counts(mine, inside.Count),
            ConceptList = list,
            Pages = ConceptScope.Pages(graph.Concepts, graph.Edges, key, ask.PageRank),
        };
    }

    // The concept's Map tab (#4830): the concept's nodes (its own node left out) ranked by links, cut to WholeMapRules.ConceptMapCap with a quota per band, and the edges among the kept nodes only.
    private static Result<WholeMapView> OpenedConceptMap(WholeMapAsk ask, WholeMapView overview, (ConceptIndex Concepts, List<GraphEdge> Edges) graph, (AreaIndex Areas, MapText Text) how)
    {
        var key = ask.Concept ?? string.Empty;
        if (!graph.Concepts.Has(key))
        {
            return UnknownConcept();
        }

        var scoped = ConceptScope.Nodes(graph.Concepts, graph.Edges, key, ask.PageRank).Where(k => k != key).Select(k => graph.Concepts.Known[k]).ToList();
        var scopedKeys = scoped.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        var inside = graph.Edges.Where(e => scopedKeys.Contains(e.From.Value) && scopedKeys.Contains(e.To.Value)).ToList();
        var kept = CutByBand(RankByLinks(scoped, inside));
        var keptKeys = kept.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        var between = inside.Where(e => keptKeys.Contains(e.From.Value) && keptKeys.Contains(e.To.Value)).ToList();
        return overview with
        {
            Detail = WholeMapDetail.Nodes,
            Nodes = Ranked(kept, how.Areas, how.Text, ask.RepoOf),
            Edges = Edges(between),
            Counts = Counts(kept, between.Count),
            ConceptMap = new WholeMapConceptMap(WholeMapRules.ConceptMapCap, scoped.Count, inside.Count),
        };
    }

    // The top WholeMapRules.ConceptMapCap of a ranked list: up to 10 of Why (records, decisions), 20 of Product and 10 of Code, each band in rank order; room a band leaves goes to the next in rank. Kept in rank order.
    private static List<GraphNode> CutByBand(List<GraphNode> ranked)
    {
        var picked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (band, quota) in _quotas)
        {
            picked.UnionWith(ranked.Where(n => BandOf(n.Key.Kind) == band).Take(quota).Select(n => n.Key.Value));
        }

        picked.UnionWith(ranked.Where(n => !picked.Contains(n.Key.Value)).Take(WholeMapRules.ConceptMapCap - picked.Count).Select(n => n.Key.Value));
        return [.. ranked.Where(n => picked.Contains(n.Key.Value))];
    }

    private static int BandOf(NodeKind kind) => kind is NodeKind.Record or NodeKind.Decision ? WhyBand : kind == NodeKind.Code ? CodeBand : ProductBand;

    private static WholeMapConceptList ConceptListOf(List<GraphNode> items, (string Tab, int Page, int Pages) at, int inTab) =>
        new(at.Tab, at.Page, at.Pages, inTab, items.Count(n => n.Key.Kind == NodeKind.Code), items.Count(n => n.Key.Kind == NodeKind.Feature), items.Count(n => TabOf(n.Key.Kind) == "record"));

    private static string TabName(string? asked) =>
        _tabs.FirstOrDefault(t => string.Equals(t, asked, StringComparison.Ordinal)) ?? "all";

    private static string TabOf(NodeKind kind) => kind == NodeKind.Code ? "code" : kind == NodeKind.Feature ? "feature" : "record";

    // The pages that relate to no concept (the first 200 in the section's order) with their actions, and the edges among them.
    private static WholeMapView OpenedPages(IReadOnlyList<string> pages, WholeMapView overview, (Dictionary<string, GraphNode> Known, List<GraphEdge> Edges) graph, (AreaIndex Areas, MapText Text, IReadOnlyDictionary<string, string?>? RepoOf) how)
    {
        List<string> listed = [.. pages.Take(PageCap)];
        var kept = listed.ToHashSet(StringComparer.Ordinal);
        var actions = graph.Edges.Where(e => e is { Type: EdgeType.On, From.Kind: NodeKind.Action } && kept.Contains(e.To.Value)).Select(e => e.From.Value);
        var shownKeys = kept.Concat(actions).ToHashSet(StringComparer.Ordinal);
        return overview with
        {
            Detail = WholeMapDetail.Nodes,
            Nodes = Nodes(shownKeys.Select(k => graph.Known[k]), how.Areas, how.Text, how.RepoOf),
            Edges = Edges([.. graph.Edges.Where(e => shownKeys.Contains(e.From.Value) && shownKeys.Contains(e.To.Value))]),
            Truncated = pages.Count > PageCap,
            Pages = listed,
        };
    }

    private static Result<WholeMapView> UnknownConcept() => ContextErrors.AreaUnknown.With("that concept isn't in this map (fix: read the concepts first, and name one of their ids)");

    private static string KindName(NodeKind kind) => kind.ToString().ToLowerInvariant();

    private static WholeMapCounts Counts(IEnumerable<GraphNode> nodes, int edges)
    {
        var list = nodes.ToList();
        return new WholeMapCounts(list.Count, edges, Enum.GetValues<NodeKind>().ToDictionary(KindName, k => list.Count(n => n.Key.Kind == k), StringComparer.Ordinal));
    }

    private static (IReadOnlyList<WholeMapArea> Areas, bool Truncated) ListAreas(IReadOnlyDictionary<string, GraphNode> known, AreaIndex areas, MapText text, IEnumerable<GraphNode>? only = null)
    {
        List<WholeMapArea> all = [.. (only ?? known.Values).Where(n => n.Key.Kind != NodeKind.Concept).GroupBy(n => areas.ByNode[n.Key.Value].Area, StringComparer.Ordinal).Select(g => Area(g.Key, [.. g], known, text))];
        return ([.. all.OrderBy(a => a.Key, StringComparer.Ordinal)], Truncated: false);
    }

    private static WholeMapArea Area(string key, List<GraphNode> members, IReadOnlyDictionary<string, GraphNode> known, MapText text)
    {
        var kinds = Enum.GetValues<NodeKind>().Select(k => (Name: KindName(k), Count: members.Count(n => n.Key.Kind == k))).Where(k => k.Count > 0).ToDictionary(k => k.Name, k => k.Count, StringComparer.Ordinal);
        if (key == AreaIndex.UnassignedKey || !known.TryGetValue(key, out var root))
        {
            return new WholeMapArea(key, AreaIndex.UnassignedLabel, Results.Trust.Trusted, members.Count, kinds, key == AreaIndex.UnassignedKey);
        }

        var trust = TrustPolicy.ForNode(root, root.Provenance == Provenance.Human);
        return new WholeMapArea(key, text.Label(root.Label, trust), trust, members.Count, kinds, Unassigned: false);
    }

    private static List<WholeMapAreaEdge> AreaEdges(List<GraphEdge> edges, AreaIndex areas, HashSet<string> listed) =>
        [.. edges
            .Where(e => e.From.Kind != NodeKind.Concept && e.To.Kind != NodeKind.Concept)
            .Select(e => (From: areas.ByNode[e.From.Value].Area, To: areas.ByNode[e.To.Value].Area, e.Type, Confirmed: e.Provenance == Provenance.Human))
            .Where(e => e.From != e.To && listed.Contains(e.From) && listed.Contains(e.To))
            .GroupBy(e => (e.From, e.To, e.Type))
            .Select(g => new WholeMapAreaEdge(g.Key.From, g.Key.To, g.Key.Type, g.Count(), g.Count(e => e.Confirmed)))
            .OrderBy(e => EdgeRules.Name(e.Type), StringComparer.Ordinal).ThenBy(e => e.From, StringComparer.Ordinal).ThenBy(e => e.To, StringComparer.Ordinal)];

    /// <summary>The repos a node index names, with how many nodes each holds, sorted by name; nodes of no single repo count for none.</summary>
    /// <param name="repoOf">Each node's repo by node key (<see cref="NodeRepos.Index"/>).</param>
    /// <returns>The repos.</returns>
    public static IReadOnlyList<WholeMapRepo> Repos(IReadOnlyDictionary<string, string?> repoOf)
    {
        ArgumentNullException.ThrowIfNull(repoOf);
        return [.. repoOf.Values.OfType<string>().GroupBy(r => r, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new WholeMapRepo(g.Key, g.Count()))];
    }

    private static List<WholeMapNode> Nodes(IEnumerable<GraphNode> nodes, AreaIndex areas, MapText text, IReadOnlyDictionary<string, string?>? repoOf) =>
        [.. nodes
            .Select(n => (Node: n, Area: AreaOf(areas, n)))
            .OrderBy(p => p.Area.Area, StringComparer.Ordinal).ThenBy(p => p.Node.Key.Kind).ThenBy(p => p.Node.Key.Value, StringComparer.Ordinal)
            .Select(p => Node(p.Node, p.Area, text, repoOf?.GetValueOrDefault(p.Node.Key.Value)))];

    // A page Paged ranked, kept in its rank order: re-sorting it by area, kind and key would put the most linked node anywhere on the page (#3674).
    private static List<WholeMapNode> Ranked(List<GraphNode> nodes, AreaIndex areas, MapText text, IReadOnlyDictionary<string, string?>? repoOf) =>
        [.. nodes.Select(n => Node(n, AreaOf(areas, n), text, repoOf?.GetValueOrDefault(n.Key.Value)))];

    private static NodeArea AreaOf(AreaIndex areas, GraphNode node) => node.Key.Kind == NodeKind.Concept ? new NodeArea(AreaIndex.ConceptBandKey, []) : areas.ByNode[node.Key.Value];

    private static WholeMapNode Node(GraphNode node, NodeArea area, MapText text, string? repo)
    {
        var confirmed = node.Provenance == Provenance.Human;
        var trust = TrustPolicy.ForNode(node, confirmed);
        return new WholeMapNode(node.Key, text.Label(node.Label, trust), node.Key.Kind, area.Area, area.AlsoIn, trust, node.Provenance, node.Confidence, confirmed) { Repo = repo, Owner = PageOrder.IsOwner(node), PageId = PageOrder.PageIdOf(node) };
    }

    private static List<WholeMapEdge> Edges(List<GraphEdge> edges) =>
        [.. edges
            .OrderBy(e => e.From.Value, StringComparer.Ordinal).ThenBy(e => e.To.Value, StringComparer.Ordinal).ThenBy(e => EdgeRules.Name(e.Type), StringComparer.Ordinal)
            .Select(e => new WholeMapEdge(e.From, e.To, e.Type, LinkIds.For(e), e.Provenance, e.Confidence, e.Provenance == Provenance.Human))];

    private static List<WholeMapLocated>? Located(IReadOnlyList<string> keys, (AreaIndex Areas, ConceptIndex Concepts) map, MapText text) =>
        keys.Count == 0 ? null : [.. keys.Select(k => new WholeMapLocated(text.Line(k), map.Areas.ByNode.TryGetValue(k, out var found) ? found.Area : null) { Concept = [.. map.Concepts.ConceptsOf(k).Select(text.Line)] })];
}
