using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>What 'context map status' shows.</summary>
/// <param name="Version">The current version.</param>
/// <param name="Counts">Its counts (a session's: only the nodes its repo implements, the records and decisions linked to them (owner decision 2026-10-15, B) and what lies between them).</param>
/// <param name="Orphaned">Overrides whose target no longer resolves.</param>
/// <param name="Retained">How many earlier versions are kept.</param>
/// <param name="ScopedTo">The repo the counts are scoped to, or null for the whole map.</param>
/// <param name="Coverage">With an anchor: the coverage of its own scope, the same record 'context lenses' serves; left out otherwise.</param>
public sealed record MapStatusView(
    MapVersion Version,
    MapCounts Counts,
    int Orphaned,
    int Retained,
    ContextRepoName? ScopedTo,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LensCoverage? Coverage = null)
{
    public bool RulesOlder { get; init; }
    public string? Checks { get; init; }
    public IReadOnlyList<RepoRoles>? Roles { get; init; }
    public IReadOnlyList<MapHead>? Heads { get; init; }
}
