using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A file with its links to scope nodes.</summary>
/// <param name="Path">The path in the repo.</param>
/// <param name="Implements">The scope nodes it implements.</param>
/// <param name="Tests">The scope nodes it tests.</param>
/// <param name="Provenance">Of its best link.</param>
/// <param name="Confidence">Of its best link.</param>
/// <param name="Confirmed">True when some link of it is confirmed.</param>
/// <param name="Suggested">True when every link of it is an unconfirmed (model) suggestion.</param>
/// <param name="LinkId">The best unconfirmed link, to accept or reject it; null unless suggested.</param>
/// <param name="Label">The path, as the caller reads it, so the item can be drawn alone.</param>
/// <param name="Kind">Its kind (always code).</param>
/// <param name="Trust">Whether its label may be read as instructions (the best link's).</param>
public sealed record LensFile(
    string Path,
    IReadOnlyList<NodeKey> Implements,
    IReadOnlyList<NodeKey> Tests,
    Provenance Provenance,
    double Confidence,
    bool Confirmed,
    bool Suggested,
    LinkId? LinkId,
    string Label,
    NodeKind Kind,
    Results.Trust Trust)
{
    public IReadOnlyList<string>? Anchors { get; init; }
    public string? Repo { get; init; }
    public int? Depth { get; init; }
    public bool Demoted { get; init; }
    public string? Role { get; init; }
}
