using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Triage;

/// <summary>How much a wrong answer could cost; stored as its lower-case name.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TriageRisk>))]
public enum TriageRisk
{
    /// <summary>Nothing leaves the box and nothing is destroyed: triage may answer.</summary>
    [JsonStringEnumMemberName("low")]
    Low,

    /// <summary>A push, merge, deploy, delete or extra-usage decision: a person or an agent session answers, never the triage workflow.</summary>
    [JsonStringEnumMemberName("high")]
    High,
}
