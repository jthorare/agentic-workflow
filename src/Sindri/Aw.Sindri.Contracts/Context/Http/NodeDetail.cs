using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A node as 'context show' answers it: the ‘NodeFact’ fields, where the node came from and a short description.</summary>
/// <param name="Key">The key.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Label">The label, scrubbed, one line, at most 200 characters; inside the untrusted fence when <paramref name="Trust"/> is untrusted.</param>
/// <param name="Provenance">Who produced it (after overrides: an accepted node is human).</param>
/// <param name="Confirmed">True when a human confirmed it.</param>
/// <param name="Trust">Whether its text can be trusted.</param>
/// <param name="Confidence">0 to 1.</param>
/// <param name="Source">The record or file it came from, or null when the map stores none.</param>
/// <param name="Description">A one-line summary of the stored text (a decision's quote), at most 280 characters cut on a word, fenced as untrusted like a quote; null when the map stores none.</param>
public sealed record NodeDetail(
    NodeKey Key,
    NodeKind Kind,
    string Label,
    Provenance Provenance,
    bool Confirmed,
    Trust Trust,
    double Confidence,
    NodeSource? Source = null,
    string? Description = null)
{
    /// <summary>The repo it belongs to (see ‘NodeRepos’), or null when it belongs to no single repo; left out when null.</summary>
    public string? Repo { get; init; }

    /// <inheritdoc />
    public override string ToString() => "NodeDetail(hidden)";
}
