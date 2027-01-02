using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What a card's agent says about the skill its column sent (issue 6774).</summary>
[JsonConverter(typeof(StrictEnumConverter<ColumnReport>))]
public enum ColumnReport
{
    /// <summary>The skill is finished.</summary>
    [JsonStringEnumMemberName("done")]
    Done,

    /// <summary>The agent can't finish it.</summary>
    [JsonStringEnumMemberName("blocked")]
    Blocked,

    /// <summary>The agent waits for a person's answer.</summary>
    [JsonStringEnumMemberName("needs-answer")]
    NeedsAnswer,

    /// <summary>The skill ended and found things to repair.</summary>
    [JsonStringEnumMemberName("findings")]
    Findings,

    /// <summary>The skill ended and found nothing.</summary>
    [JsonStringEnumMemberName("clean")]
    Clean,

    /// <summary>The work can be merged.</summary>
    [JsonStringEnumMemberName("ready")]
    Ready,

    /// <summary>The work is merged.</summary>
    [JsonStringEnumMemberName("merged")]
    Merged,
}
