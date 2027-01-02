using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Missions;

/// <summary>A part of the post-ship audit that closes every mission.</summary>
[JsonConverter(typeof(StrictEnumConverter<MissionAuditPart>))]
public enum MissionAuditPart
{
    /// <summary>The main flow works end to end in the running product.</summary>
    [JsonStringEnumMemberName("liveDelivery")]
    LiveDelivery,

    /// <summary>The merged diff holds no dead shim and no duplicate code or docs.</summary>
    [JsonStringEnumMemberName("sprawl")]
    Sprawl,

    /// <summary>Latency, memory, build time or tokens, before and after.</summary>
    [JsonStringEnumMemberName("performance")]
    Performance,
}
