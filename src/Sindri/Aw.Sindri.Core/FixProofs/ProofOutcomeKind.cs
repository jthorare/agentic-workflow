using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Whether the evidence can be checked without a person.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofOutcomeKind>))]
public enum ProofOutcomeKind
{
    /// <summary>Objective.</summary>
    [JsonStringEnumMemberName("objective")]
    Objective,

    /// <summary>Subjective.</summary>
    [JsonStringEnumMemberName("subjective")]
    Subjective,
}
