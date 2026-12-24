using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Missions;

/// <summary>Where one stage of a mission stands.</summary>
[JsonConverter(typeof(StrictEnumConverter<MissionStageState>))]
public enum MissionStageState
{
    /// <summary>A stage it needs has not merged, or it has not started yet.</summary>
    [JsonStringEnumMemberName("waiting")]
    Waiting,

    /// <summary>Its agent works.</summary>
    [JsonStringEnumMemberName("running")]
    Running,

    /// <summary>Its pull request is open.</summary>
    [JsonStringEnumMemberName("pr-open")]
    PrOpen,

    /// <summary>Its pull request passed its checks.</summary>
    [JsonStringEnumMemberName("proven")]
    Proven,

    /// <summary>Merged.</summary>
    [JsonStringEnumMemberName("merged")]
    Merged,

    /// <summary>Held back; the row says why.</summary>
    [JsonStringEnumMemberName("held")]
    Held,

    /// <summary>The last attempt failed; the row says why.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed,
}
