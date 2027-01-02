using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>What a proof establishes for the card now. The recorded verdict still describes the original commits.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofStatus>))]
public enum ProofStatus
{
    /// <summary>The check failed three times before the fix and passed three times after it.</summary>
    [JsonStringEnumMemberName("proven")]
    Proven = 1,

    /// <summary>The fault remains or the check never showed it.</summary>
    [JsonStringEnumMemberName("unproven")]
    Unproven = 2,

    /// <summary>The results are mixed, a run is missing or the head is unknown.</summary>
    [JsonStringEnumMemberName("inconclusive")]
    Inconclusive = 3,

    /// <summary>The card's head or its check changed.</summary>
    [JsonStringEnumMemberName("stale")]
    Stale = 4,
}
