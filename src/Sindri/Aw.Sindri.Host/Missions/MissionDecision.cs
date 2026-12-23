using System.Text.Json.Serialization;

namespace Aw.Sindri.Host.Missions;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record MissionDecision
{
    public required string Id { get; init; }

    public required string Text { get; init; }
}
