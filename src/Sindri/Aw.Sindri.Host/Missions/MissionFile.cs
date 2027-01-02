using System.Text.Json.Serialization;
using Aw.Sindri.Core.Missions;

namespace Aw.Sindri.Host.Missions;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record MissionFile
{
    public required int SchemaVersion { get; init; }

    public required string Goal { get; init; }

    public required IReadOnlyDictionary<string, string> Cards { get; init; }

    public IReadOnlyDictionary<string, string> MergeSuggest { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    // why not required: a packet without it gets SND-MISSION-016 and its fix, not a schema error
    public IReadOnlyList<MissionProofCriterion>? ProofCriteria { get; init; }

    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }
}
