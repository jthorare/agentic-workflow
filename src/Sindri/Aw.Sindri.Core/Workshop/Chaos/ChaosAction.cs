using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>Chaos action applied to a matching request in the deterministic schedule.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChaosAction>))]
public enum ChaosAction
{
    /// <summary>Holds matching requests in the bounded queue until a named barrier releases.</summary>
    [JsonStringEnumMemberName("holdUntil")]
    HoldUntil = 0,

    /// <summary>Delays matching requests by a configured number of milliseconds.</summary>
    [JsonStringEnumMemberName("delay")]
    Delay = 1,

    /// <summary>Drops matching requests without forwarding upstream.</summary>
    [JsonStringEnumMemberName("drop")]
    Drop = 2,

    /// <summary>Replays matching requests multiple times upstream (Owned origins only for writes).</summary>
    [JsonStringEnumMemberName("duplicate")]
    Duplicate = 3,
}
