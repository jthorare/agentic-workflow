using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Projects.Truth;

/// <summary>What an open PR of a project waits on, from Sindri's own PR records (project truth, issues 3718 and 3720).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ProjectPrState>))]
public enum ProjectPrState
{
    /// <summary>A draft.</summary>
    [JsonStringEnumMemberName("draft")]
    Draft,

    /// <summary>Open, nothing blocks it that Sindri can see.</summary>
    [JsonStringEnumMemberName("ready")]
    Ready,

    /// <summary>The newest summary of its head says CI failed.</summary>
    [JsonStringEnumMemberName("ciRed")]
    CiRed,

    /// <summary>Open, and no CI summary of its current head exists yet (never counted as green).</summary>
    [JsonStringEnumMemberName("unknown")]
    Unknown,

    /// <summary>A review is requested, or commits landed after a review.</summary>
    [JsonStringEnumMemberName("waiting")]
    Waiting,

    /// <summary>GitHub says this open PR has a merge conflict.</summary>
    [JsonStringEnumMemberName("conflict")]
    Conflict,

    /// <summary>A reviewer's latest verdict requests changes.</summary>
    [JsonStringEnumMemberName("changesRequested")]
    ChangesRequested,
}
