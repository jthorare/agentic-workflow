using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>What proposing wrote; 'current' is never touched.</summary>
/// <param name="Draft">The draft the rows went to (opened as a copy of current when there was none); null when a withdrawal found no draft to touch.</param>
/// <param name="Added">New 'propose' rows.</param>
/// <param name="Existing">Surfaces already in the map or already proposed (idempotent: no row).</param>
/// <param name="Rejected">Surfaces a person rejected earlier (never re-proposed: no row).</param>
/// <param name="Rows">The ids of the 'propose' rows this run has in the draft for the call's surfaces, written now or before, in id order: what an event about the proposal is keyed by. Not on the wire.</param>
public sealed record ProposeResult(MapVersion? Draft, int Added, int Existing, int Rejected, [property: JsonIgnore] IReadOnlyList<OverrideId>? Rows = null)
{
    public int Withdrawn { get; init; }
    public int Kept { get; init; }
    public IReadOnlyList<string>? WithdrawnRows { get; init; }
}
