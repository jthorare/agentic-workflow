using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>Outcome recorded by the chaos scheduler for an intercepted request.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChaosDisposition>))]
public enum ChaosDisposition
{
    /// <summary>No rule matched; request proceeds normally.</summary>
    [JsonStringEnumMemberName("passThrough")]
    PassThrough = 0,

    /// <summary>Request was delayed before forwarding.</summary>
    [JsonStringEnumMemberName("delayed")]
    Delayed = 1,

    /// <summary>Request was held on a barrier and released.</summary>
    [JsonStringEnumMemberName("heldAndReleased")]
    HeldAndReleased = 2,

    /// <summary>Request was dropped by a Drop rule.</summary>
    [JsonStringEnumMemberName("dropped")]
    Dropped = 3,

    /// <summary>Request was scheduled for duplicated upstream delivery.</summary>
    [JsonStringEnumMemberName("duplicated")]
    Duplicated = 4,

    /// <summary>Rule execution was refused by the D5 trust guard.</summary>
    [JsonStringEnumMemberName("refused")]
    Refused = 5,

    /// <summary>Bounded hold queue was full, so the request was rejected without blocking.</summary>
    [JsonStringEnumMemberName("queueFull")]
    QueueFull = 6,
}
