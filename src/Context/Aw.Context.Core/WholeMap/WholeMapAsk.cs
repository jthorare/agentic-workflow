namespace Aw.Context.Core.WholeMap;

/// <summary>What one answer is built for: the map it reads, how much to send and which keys to place.</summary>
/// <param name="Basis">The map version the graph is.</param>
/// <param name="Detail">What was asked: auto, nodes or areas.</param>
/// <param name="Locate">The keys to place.</param>
/// <param name="Area">The key of one area to open on its own, or null.</param>
public sealed record WholeMapAsk(WholeMapBasis Basis, WholeMapDetail Detail, IReadOnlyList<string> Locate, string? Area = null)
{
    /// <summary>The key of one concept to open on its own (its members and what lies two levels below them), or null; 'concept:other' opens the members no concept takes. Together with an area, the area's nodes that scope holds.</summary>
    public string? Concept { get; init; }

    /// <summary>When a concept is opened: the tab of its member list to answer ('all', 'code', 'feature' or 'record'; #3674), or null for the concept's whole map. The list holds the concept's members and the code its features are implemented by, ranked, <see cref="WholeMapRules.AreaPageSize"/> a page.</summary>
    public string? ConceptTab { get; init; }

    /// <summary>Which page (1-based) of an opened area's ranked nodes to answer, <see cref="WholeMapRules.AreaPageSize"/> a page.</summary>
    public int Page { get; init; } = 1;

    /// <summary>True to answer with the pages that relate to no concept (<see cref="PagesInNoConcept"/>) and their actions, up to the section's cap, in place of the whole map.</summary>
    public bool PagesInNoConcept { get; init; }

    /// <summary>Each of the profile's pages by id with its index in the profile (the order <see cref="Map.PageOverlay"/> lays them in), so owner-named pages list in profile order; empty keeps them in node order.</summary>
    public IReadOnlyDictionary<string, int> PageRank { get; init; } = new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>The repos the whole map holds nodes of (counted over the map before any repo cut), for the page's repo picker.</summary>
    public IReadOnlyList<WholeMapRepo> Repos { get; init; } = [];

    /// <summary>Each node's repo by node key (<see cref="Graph.NodeRepos.Index"/> over the map before any repo cut), or null to leave the nodes' repos out.</summary>
    public IReadOnlyDictionary<string, string?>? RepoOf { get; init; }

    /// <summary>The <see cref="ConceptTab"/> that answers the concept's Map tab (#4830): a ranked cut of <see cref="WholeMapRules.ConceptMapCap"/> nodes and the edges among them, in place of a member list.</summary>
    public const string MapTab = "map";
}
