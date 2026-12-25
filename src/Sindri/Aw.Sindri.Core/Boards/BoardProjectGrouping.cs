using System.Text.Json.Serialization;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Core.Boards;

/// <summary>Cards already on a board grouped under their stable Linear project key, with an ungrouped section when any card has no project (issue 5253).</summary>
/// <param name="Groups">Project groups ordered by name then stable key, followed by the ungrouped section (Key is null) when non-empty.</param>
/// <param name="Stale">True when stored Linear project data is missing, failing, or past the freshness window.</param>
/// <param name="Linear">The stored Linear project feed freshness, or null when unavailable.</param>
/// <param name="StaleReason">Why the project data is flagged stale; null when fresh.</param>
public sealed record BoardProjectGrouping(
    IReadOnlyList<BoardProjectGroup> Groups,
    bool Stale,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProjectSourceFreshness? Linear = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StaleReason = null);
