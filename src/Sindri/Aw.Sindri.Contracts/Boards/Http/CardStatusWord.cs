using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The words a card's chip says (seam A).</summary>
[JsonConverter(typeof(StrictEnumConverter<CardStatusWord>))]
public enum CardStatusWord
{
    /// <summary>The owner took the card out of automation.</summary>
    [JsonStringEnumMemberName("Hands-off")]
    HandsOff,

    /// <summary>A person must act.</summary>
    [JsonStringEnumMemberName("Needs you")]
    NeedsYou,

    /// <summary>A step's agent works.</summary>
    [JsonStringEnumMemberName("Running")]
    Running,

    /// <summary>The card's Mate works.</summary>
    [JsonStringEnumMemberName("Mate")]
    Mate,

    /// <summary>A run waits on something outside, such as checks.</summary>
    [JsonStringEnumMemberName("Waiting")]
    Waiting,

    /// <summary>The card is in the last column and shipped.</summary>
    [JsonStringEnumMemberName("Shipped")]
    Shipped,

    /// <summary>The card is in the last column and its pull request merged.</summary>
    [JsonStringEnumMemberName("Merged")]
    Merged,

    /// <summary>The card is in the last column.</summary>
    [JsonStringEnumMemberName("Done")]
    Done,

    /// <summary>The last run failed.</summary>
    [JsonStringEnumMemberName("Stopped")]
    Stopped,

    /// <summary>Nothing else fits.</summary>
    [JsonStringEnumMemberName("Idle")]
    Idle,
}
