using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A Linear project's health, from its newest project update (projects page spec §3).</summary>
[JsonConverter(typeof(StrictEnumConverter<ProjectHealth>))]
public enum ProjectHealth
{
    /// <summary>On track.</summary>
    [JsonStringEnumMemberName("onTrack")]
    OnTrack,

    /// <summary>At risk.</summary>
    [JsonStringEnumMemberName("atRisk")]
    AtRisk,

    /// <summary>Off track.</summary>
    [JsonStringEnumMemberName("offTrack")]
    OffTrack,
}
