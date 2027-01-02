using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Missions;

/// <summary>Who can decide a mission's proof criterion.</summary>
[JsonConverter(typeof(StrictEnumConverter<MissionProofKind>))]
public enum MissionProofKind
{
    /// <summary>A command, a count or a measurement decides it.</summary>
    [JsonStringEnumMemberName("objective")]
    Objective,

    /// <summary>A person has to look.</summary>
    [JsonStringEnumMemberName("subjective")]
    Subjective,
}
