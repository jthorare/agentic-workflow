using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Results;
using Aw.Kernel;

namespace Aw.Context.Core.WholeMap;

public static partial class WholeMapBuilder
{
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
}
