using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Whether the evidence can be checked without a person.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofOutcomeKind>))]
public enum ProofOutcomeKind
{
    /// <summary>A program can check it.</summary>
    [JsonStringEnumMemberName("objective")]
    Objective,

    /// <summary>A person must look at it.</summary>
    [JsonStringEnumMemberName("subjective")]
    Subjective,
}
