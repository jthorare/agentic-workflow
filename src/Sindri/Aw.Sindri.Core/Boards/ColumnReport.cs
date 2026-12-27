using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>What a card's agent says about the skill its column sent (issue 6774).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ColumnReport>))]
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
}
