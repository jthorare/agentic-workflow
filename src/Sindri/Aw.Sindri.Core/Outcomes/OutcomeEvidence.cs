using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Outcomes;

/// <summary>What one <see cref="OutcomeObservation"/> says about its unit (issue 5262).</summary>
[JsonConverter(typeof(StrictEnumConverter<OutcomeEvidence>))]
public enum OutcomeEvidence
{
    /// <summary>The unit entered scope under the definition's eligibility rule. Only this makes a unit eligible.</summary>
    [JsonStringEnumMemberName("enrolled")]
    Enrolled = 1,

    /// <summary>One attempt at the unit's work. A retry is another attempt of the same unit, never another unit.</summary>
    [JsonStringEnumMemberName("attempt")]
    Attempt,

    /// <summary>A confirmed success: an adjudicated outcome, never a guess from a finished node.</summary>
    [JsonStringEnumMemberName("success")]
    Success,

    /// <summary>A confirmed failure: an adjudicated outcome such as a correction, never a count of comments.</summary>
    [JsonStringEnumMemberName("failure")]
    Failure,
}
