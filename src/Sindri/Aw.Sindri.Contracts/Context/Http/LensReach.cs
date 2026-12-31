using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A node outside the own scope that the anchor's neighborhood or cascade reaches.</summary>
/// <param name="Node">The key.</param>
/// <param name="Label">The label as the caller reads it.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Provenance">Who produced it.</param>
/// <param name="Confidence">0 to 1.</param>
/// <param name="Confirmed">True when a human or the extractor stands behind it, or an accepted override.</param>
/// <param name="Trust">Whether its label may be read as instructions.</param>
/// <param name="Depth">Edges from the anchor (neighbors) or cascade levels (affects).</param>
/// <param name="Path">The hops, each '&lt;edge type&gt; &lt;node key&gt;' (neighbors) or the cascade's own words (affects).</param>
public sealed record LensReach(
    NodeKey Node,
    string Label,
    NodeKind Kind,
    Provenance Provenance,
    double Confidence,
    bool Confirmed,
    Results.Trust Trust,
    int Depth,
    IReadOnlyList<string> Path)
{
    public IReadOnlyList<string>? Anchors { get; init; }
    public string? Repo { get; init; }
}
