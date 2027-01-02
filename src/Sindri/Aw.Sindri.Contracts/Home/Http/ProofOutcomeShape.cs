using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The comparison reported by a proof.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofOutcomeShape>))]
public enum ProofOutcomeShape
{
    /// <summary>A number before and after.</summary>
    [JsonStringEnumMemberName("metricDelta")]
    MetricDelta,

    /// <summary>A behavior that must hold.</summary>
    [JsonStringEnumMemberName("invariant")]
    Invariant,
}
