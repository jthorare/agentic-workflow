using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Whether a card is proven now.</summary>
[JsonConverter(typeof(StrictEnumConverter<BoardProofStatus>))]
public enum BoardProofStatus
{
    /// <summary>No passing proof.</summary>
    [JsonStringEnumMemberName("unproven")]
    Unproven,

    /// <summary>A passing proof of the newest commit.</summary>
    [JsonStringEnumMemberName("proven")]
    Proven,

    /// <summary>A passing proof that a person must still look at.</summary>
    [JsonStringEnumMemberName("subjectivePending")]
    SubjectivePending,

    /// <summary>A proof of an earlier commit.</summary>
    [JsonStringEnumMemberName("stale")]
    Stale,

    /// <summary>The owner asks for no proof of the commit.</summary>
    [JsonStringEnumMemberName("exempt")]
    Exempt,
}
