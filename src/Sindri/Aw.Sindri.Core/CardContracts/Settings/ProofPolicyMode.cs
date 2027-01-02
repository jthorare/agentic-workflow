using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.CardContracts.Settings;

/// <summary>What a card's proof has to show.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofPolicyMode>))]
public enum ProofPolicyMode
{
    /// <summary>At least one measured value got better.</summary>
    [JsonStringEnumMemberName("metricDelta")]
    MetricDelta,

    /// <summary>What held before still holds; a value that got better counts too.</summary>
    [JsonStringEnumMemberName("invariantOnly")]
    InvariantOnly,

    /// <summary>The owner looked at one commit and asks for no proof of it.</summary>
    [JsonStringEnumMemberName("exempt")]
    Exempt,
}
