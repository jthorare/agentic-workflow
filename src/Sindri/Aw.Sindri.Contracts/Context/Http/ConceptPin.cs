using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A concept the owner pinned in the profile's 'index.concepts' (context concepts note §3): it takes its members first, and derived concepts fill the rest.</summary>
/// <param name="Id">The slug of its key ('scheduling' pins concept:scheduling), or null to derive one from the name.</param>
/// <param name="Name">What the map shows.</param>
/// <param name="Summary">A line about it, or null.</param>
/// <param name="Features">Feature node keys or key globs ('feature:shifts', 'feature:shifts.*') it holds.</param>
/// <param name="Paths">Repo-relative file globs; the features implemented there belong to it.</param>
/// <param name="DependsOn">Ids of the pins it declares it depends on (a Human 'depends-on' edge, spec 2026-10-27 §10.3).</param>
/// <param name="Owns">Names of the data stores it declares it owns, as the data-store extractor names them (a Human 'writes' edge).</param>
public sealed record ConceptPin(
    ConceptId? Id,
    string Name,
    string? Summary,
    IReadOnlyList<string> Features,
    IReadOnlyList<string> Paths,
    IReadOnlyList<string> DependsOn,
    IReadOnlyList<string> Owns)
{
    /// <summary>Other words the owner uses for it; a question using one anchors on the concept. Not part of the map hash (an alias edit rebuilds nothing).</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];
}
