using System.Text.Json.Serialization;

namespace Aw.Sindri.Host.Missions;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record MissionFile
{
    public required int SchemaVersion { get; init; }

    public required string Goal { get; init; }

    public required IReadOnlyDictionary<string, string> Cards { get; init; }

    public IReadOnlyDictionary<string, string> MergeSuggest { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }
}
