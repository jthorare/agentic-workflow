using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>The comparison reported by a proof.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofOutcomeShape>))]
public enum ProofOutcomeShape
{
    /// <summary>Metric Delta.</summary>
    [JsonStringEnumMemberName("metricDelta")]
    MetricDelta,

    /// <summary>Invariant.</summary>
    [JsonStringEnumMemberName("invariant")]
    Invariant,
}
