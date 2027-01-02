using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What a card's proof has to show.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofPolicyMode>))]
public enum ProofPolicyMode
{
    /// <summary>At least one measured value got better.</summary>
    [JsonStringEnumMemberName("metricDelta")]
    MetricDelta,

    /// <summary>What held before still holds.</summary>
    [JsonStringEnumMemberName("invariantOnly")]
    InvariantOnly,

    /// <summary>The owner asks for no proof of one commit.</summary>
    [JsonStringEnumMemberName("exempt")]
    Exempt,
}
