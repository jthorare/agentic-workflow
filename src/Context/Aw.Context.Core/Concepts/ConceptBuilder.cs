using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Pages;
using Aw.Context.Core.Results;
using Aw.Context.Core.WholeMap;
using Aw.Kernel;

namespace Aw.Context.Core.Concepts;

/// <summary>Builds the concepts answers from a graph (the read side of the concept layer). Pure apart from the text policy it writes names with.</summary>
public static class ConceptBuilder
{
    private const string OtherName = "Other";
    private const string CodeKeyPrefix = "code:";

    /// <summary>One page of the concepts of a graph.</summary>
    /// <param name="basis">The map version and repo the answer is for.</param>
    /// <param name="query">The filter and the page.</param>
    /// <param name="graph">The graph the caller may see.</param>
    /// <param name="text">The caller's text policy.</param>
    /// <param name="pins">The pins the caller sees; a pin's definition and aliases are read from them over the map's. Null reads none.</param>
    /// <returns>The view, or SND-CONTEXT-006 for a bad page.</returns>
    public static Result<ConceptsView> Build(ConceptsBasis basis, ConceptsQuery query, GraphSnapshot graph, MapText text, PinSet? pins = null)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(text);
        var slice = ConceptPages.Slice(basis.MapVersion, query.Page);
        if (slice.IsError)
        {
            return slice.Error;
        }

        var (known, edges) = Known(graph);
        var index = ConceptIndex.Of(known, edges);
        var (kept, twinsOf) = ConceptFolding.Apply(index, pins);
        var matching = kept.Where(n => Matches(index, n, query.Q) || TwinsOf(twinsOf, n).Any(t => Matches(index, t, query.Q))).ToList();
        var (offset, size) = slice.Value;
        var page = matching.Skip(offset).Take(size).ToList();
        var end = offset + page.Count;
        var other = new ConceptOther(NodeKey.From(ConceptKeys.Other), OtherName, Size(index, index.MembersOf(ConceptKeys.Other)));
        var pages = PageReader.ByConcept(graph);
        var rows = page.Select(n => Fold(Row(index, n, text, pins, pages.GetValueOrDefault(n.Key.Value)) with { LastChanged = LastChanged(index, ConceptFolding.Members(index, n.Key.Value, TwinsOf(twinsOf, n)), basis.Changed) }, index, n, TwinsOf(twinsOf, n), text)).ToList();
        return new ConceptsView(1, basis.Repo, basis.MapVersion, kept.Count == 0 ? ConceptStates.Empty : ConceptStates.Ok, Code: null, rows, other, Links(index, edges, page), ConceptPages.Next(basis.MapVersion, end, matching.Count)) { PagesInNoConcept = PagesInNoConcept.Of(graph).Count };
    }

    /// <summary>The repo-relative paths of the code files behind the concepts of one page: what the caller asks git for before <see cref="Build"/>.</summary>
    /// <param name="basis">The map version and repo the answer is for.</param>
    /// <param name="query">The filter and the page.</param>
    /// <param name="graph">The graph the caller may see.</param>
    /// <returns>The distinct paths in ordinal order; none for a bad page.</returns>
    public static IReadOnlyList<string> CodePaths(ConceptsBasis basis, ConceptsQuery query, GraphSnapshot graph)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(graph);
        var slice = ConceptPages.Slice(basis.MapVersion, query.Page);
        if (slice.IsError)
        {
            return [];
        }

        var (known, edges) = Known(graph);
        var index = ConceptIndex.Of(known, edges);
        var (offset, size) = slice.Value;
        var page = index.Concepts.Where(n => Matches(index, n, query.Q)).Skip(offset).Take(size);
        return [.. page.SelectMany(n => index.CodeKeysOf(index.MembersOf(n.Key.Value))).Select(CodePath).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    private static IReadOnlyList<GraphNode> TwinsOf(Dictionary<string, List<GraphNode>> twinsOf, GraphNode node) => twinsOf.TryGetValue(node.Key.Value, out var twins) ? twins : [];

    // The kept row stands for its twins: their names in Also, and the union of their members in the counts (a partition, so it adds up).
    private static ConceptRow Fold(ConceptRow row, ConceptIndex index, GraphNode node, IReadOnlyList<GraphNode> twins, MapText text)
    {
        if (twins.Count == 0)
        {
            return row;
        }

        var members = ConceptFolding.Members(index, node.Key.Value, twins);
        return row with { Size = Size(index, members), Also = [.. twins.Select(t => text.Label(t.Label, TrustPolicy.ForNode(t, t.Provenance == Provenance.Human)))] };
    }

    private static string CodePath(string codeKey) => codeKey[CodeKeyPrefix.Length..];

    /// <summary>The repo-relative paths of each concept's code files, by concept id: what a kept answer stores so its rows' last change can be laid over them on every read (issue 3676).</summary>
    /// <param name="concepts">The concepts of the page.</param>
    /// <param name="graph">The graph the caller may see.</param>
    /// <param name="pins">The pins the caller sees (a pin never folds); null reads none. A kept concept's paths include its twins'.</param>
    /// <returns>The distinct paths of each concept in ordinal order.</returns>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> CodePathsOf(IEnumerable<NodeKey> concepts, GraphSnapshot graph, PinSet? pins = null)
    {
        ArgumentNullException.ThrowIfNull(concepts);
        ArgumentNullException.ThrowIfNull(graph);
        var (known, edges) = Known(graph);
        var index = ConceptIndex.Of(known, edges);
        var (_, twinsOf) = ConceptFolding.Apply(index, pins);
        return concepts.Where(c => index.Has(c.Value)).DistinctBy(c => c.Value, StringComparer.Ordinal).ToDictionary(c => c.Value,
            IReadOnlyList<string> (c) => [.. index.CodeKeysOf(ConceptFolding.Members(index, c.Value, twinsOf.GetValueOrDefault(c.Value) ?? [])).Select(CodePath).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)], StringComparer.Ordinal);
    }

    // The newest known change time of the concept's code files, or null when git knew none of them.
    private static DateTimeOffset? LastChanged(ConceptIndex index, IReadOnlyList<string> members, IReadOnlyDictionary<string, DateTimeOffset>? changed)
    {
        DateTimeOffset? newest = null;
        if (changed is null)
        {
            return newest;
        }

        foreach (var path in index.CodeKeysOf(members).Select(CodePath))
        {
            if (changed.TryGetValue(path, out var at) && (newest is null || at > newest))
            {
                newest = at;
            }
        }

        return newest;
    }

    /// <summary>One page of one concept's members.</summary>
    /// <param name="basis">The map version and repo the answer is for.</param>
    /// <param name="query">The concept and the page.</param>
    /// <param name="graph">The graph the caller may see.</param>
    /// <param name="text">The caller's text policy.</param>
    /// <param name="pins">The pins the caller sees (a pin never folds); null reads none. A kept concept lists its twins' members too.</param>
    /// <returns>The view, SND-CONTEXT-006 for a bad page, or SND-CONTEXT-003 for a concept the map lacks.</returns>
    public static Result<ConceptMembersView> Members(ConceptsBasis basis, ConceptMembersQuery query, GraphSnapshot graph, MapText text, PinSet? pins = null)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(text);
        var slice = ConceptPages.Slice(basis.MapVersion, query.Page);
        if (slice.IsError)
        {
            return slice.Error;
        }

        var (known, edges) = Known(graph);
        var index = ConceptIndex.Of(known, edges);
        if (!index.Has(query.Concept.Value))
        {
            return ContextErrors.UnknownAnchor.With("that concept isn't in this map (fix: read the concepts first, and name one of their ids)");
        }

        var (_, twinsOf) = ConceptFolding.Apply(index, pins);
        var all = ConceptFolding.Members(index, query.Concept.Value, twinsOf.GetValueOrDefault(query.Concept.Value) ?? []);
        var (offset, size) = slice.Value;
        var page = all.Skip(offset).Take(size).Select(k => Member(known[k], text)).ToList();
        return new ConceptMembersView(1, basis.Repo, basis.MapVersion, query.Concept, page, ConceptPages.Next(basis.MapVersion, offset + page.Count, all.Count));
    }

    private static (Dictionary<string, GraphNode> Known, List<GraphEdge> Edges) Known(GraphSnapshot graph)
    {
        var known = graph.Nodes.GroupBy(n => n.Key.Value, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        return (known, [.. graph.Edges.Where(e => known.ContainsKey(e.From.Value) && known.ContainsKey(e.To.Value))]);
    }

    private static bool Matches(ConceptIndex index, GraphNode concept, string? q)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return true;
        }

        var needle = q.Trim();
        return Has(concept.Label, needle) || Has(NodeAttributes.String(concept, "summary"), needle)
            || index.MembersOf(concept.Key.Value).Any(m => Has(index.Known[m].Label, needle));
    }

    private static bool Has(string? haystack, string needle) => haystack?.Contains(needle, StringComparison.OrdinalIgnoreCase) == true;

    private static IReadOnlyList<string>? Suggested(ConceptPageSet? pages) => pages is { Suggested.Count: > 0 } ? pages.Suggested : null;

    private static ConceptRow Row(ConceptIndex index, GraphNode node, MapText text, PinSet? pins, ConceptPageSet? pages)
    {
        var trust = TrustPolicy.ForNode(node, node.Provenance == Provenance.Human);
        var pinned = pins?.IsPinned(node.Key) == true;
        var own = pinned ? pins : null;
        var summary = Summary(node, own, text, trust);
        var source = string.Equals(NodeAttributes.String(node, "source"), "override", StringComparison.Ordinal) ? "override" : "derived";
        var citations = node.EvidenceOrEmpty.Select(e => new ConceptCitation(text.Line(e.Key.Value), e.Span)).ToList();
        var terms = ConceptTermsAttribute.Of(node).Select(t => text.Label(t, trust)).ToList();
        var aliases = own?.AliasesOf(node.Key).Select(a => text.Label(a, trust)).ToList() ?? [];
        return new ConceptRow(node.Key, text.Label(node.Label, trust), summary, source, Size(index, index.MembersOf(node.Key.Value)), citations) { Terms = terms.Count == 0 ? null : terms, Pinned = pinned, Aliases = aliases.Count == 0 ? null : aliases, Pages = pages?.Count ?? 0, SuggestedPages = Suggested(pages) };
    }

    // A pin's definition is the approved profile's, over the node's from the last build.
    private static string Summary(GraphNode node, PinSet? own, MapText text, Results.Trust trust) =>
        (own?.SummaryOf(node.Key) ?? NodeAttributes.String(node, "summary")) is { Length: > 0 } written ? text.Excerpt(written, trust, NodeAttributes.SummaryMax) : string.Empty;

    private static ConceptSize Size(ConceptIndex index, IReadOnlyList<string> members) =>
        new(Count(index, members, NodeKind.Feature), Count(index, members, NodeKind.Record), Count(index, members, NodeKind.Decision), index.CodeOf(members));

    private static int Count(ConceptIndex index, IReadOnlyList<string> members, NodeKind kind) => members.Count(m => index.Known[m].Key.Kind == kind);

    // The member edges between two concepts, summed, for every pair with an end on the page; 'concept:other' takes part like any concept.
    private static List<ConceptLink> Links(ConceptIndex index, List<GraphEdge> edges, List<GraphNode> page)
    {
        var onPage = page.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        var weights = new Dictionary<(string From, string To), int>();
        foreach (var edge in edges.Where(e => e.Type != EdgeType.BelongsTo))
        {
            foreach (var (from, to) in index.ConceptsOf(edge.From.Value).SelectMany(a => index.ConceptsOf(edge.To.Value).Where(b => a != b).Select(b => (a, b))).Where(p => onPage.Contains(p.a) || onPage.Contains(p.b)))
            {
                weights[(from, to)] = weights.GetValueOrDefault((from, to)) + 1;
            }
        }

        return [.. weights.OrderBy(w => w.Key.From, StringComparer.Ordinal).ThenBy(w => w.Key.To, StringComparer.Ordinal).Select(w => new ConceptLink(NodeKey.From(w.Key.From), NodeKey.From(w.Key.To), w.Value))];
    }

    private static ConceptMember Member(GraphNode node, MapText text) =>
        new(text.Line(node.Key.Value), node.Key.Kind.ToString().ToLowerInvariant(), text.Label(node.Label, TrustPolicy.ForNode(node, node.Provenance == Provenance.Human)));
}
