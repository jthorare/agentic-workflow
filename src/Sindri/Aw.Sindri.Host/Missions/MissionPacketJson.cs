using System.Text.Json.Serialization;
using Aw.Packets.Core.Model;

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

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record MissionDecision
{
    public required string Id { get; init; }

    public required string Text { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record MissionDecisionsFile
{
    public required int SchemaVersion { get; init; }

    public required IReadOnlyList<MissionDecision> Decisions { get; init; }

    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }
}

[JsonSerializable(typeof(TaskPlan))]
[JsonSerializable(typeof(MissionFile))]
[JsonSerializable(typeof(MissionDecisionsFile))]
internal sealed partial class MissionPacketJsonContext : JsonSerializerContext;
