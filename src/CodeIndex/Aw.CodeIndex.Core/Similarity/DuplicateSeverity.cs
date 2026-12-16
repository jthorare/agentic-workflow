using System.Text.Json.Serialization;

namespace Aw.CodeIndex.Core.Similarity;

/// <summary>How much a duplicate matters, in /review's words (issue 4928).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DuplicateSeverity>))]
public enum DuplicateSeverity
{
    /// <summary>A near-exact repeat of non-trivial logic that calls the same things: reuse the existing symbol.</summary>
    [JsonStringEnumMemberName("blocking")]
    Blocking,

    /// <summary>A close repeat worth fixing.</summary>
    [JsonStringEnumMemberName("issue")]
    Issue,

    /// <summary>A borderline match: a small helper, or a looser structural match.</summary>
    [JsonStringEnumMemberName("suggestion")]
    Suggestion,
}
