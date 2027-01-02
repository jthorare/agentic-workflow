using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Where a decision stands.</summary>
[JsonConverter(typeof(StrictEnumConverter<DecisionState>))]
public enum DecisionState
{
    /// <summary>Waiting for an answer.</summary>
    [JsonStringEnumMemberName("pending")]
    Pending,

    /// <summary>The owner or a session chose an option.</summary>
    [JsonStringEnumMemberName("decided")]
    Decided,

    /// <summary>Its item was closed first.</summary>
    [JsonStringEnumMemberName("voided")]
    Voided,
}
