using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Missions;

/// <summary>Where a mission stands.</summary>
[JsonConverter(typeof(StrictEnumConverter<MissionState>))]
public enum MissionState
{
    /// <summary>Its plan is being made.</summary>
    [JsonStringEnumMemberName("planning")]
    Planning,

    /// <summary>The plan waits for the owner's approval.</summary>
    [JsonStringEnumMemberName("to-approve")]
    ToApprove,

    /// <summary>Its stages are being built.</summary>
    [JsonStringEnumMemberName("building")]
    Building,

    /// <summary>Nothing starts and nothing merges until it is resumed. Resume accepts it.</summary>
    [JsonStringEnumMemberName("paused")]
    Paused,

    /// <summary>The plan changed and the new revision waits for review. Approve accepts it; Resume does not.</summary>
    [JsonStringEnumMemberName("replanning")]
    Replanning,

    /// <summary>Every stage merged; the closing checks are open.</summary>
    [JsonStringEnumMemberName("closing-checks")]
    ClosingChecks,

    /// <summary>Finished.</summary>
    [JsonStringEnumMemberName("done")]
    Done,

    /// <summary>Cancelled by the owner.</summary>
    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}
