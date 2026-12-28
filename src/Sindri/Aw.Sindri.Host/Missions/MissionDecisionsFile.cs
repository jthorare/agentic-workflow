using System.Text.Json.Serialization;

namespace Aw.Sindri.Host.Missions;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record MissionDecisionsFile
{
    public required int SchemaVersion { get; init; }

    public required IReadOnlyList<MissionDecision> Decisions { get; init; }

    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }
}
