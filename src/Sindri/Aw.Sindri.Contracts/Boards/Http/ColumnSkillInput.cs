using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The value of the card that a column's skill gets as its argument.</summary>
[JsonConverter(typeof(StrictEnumConverter<ColumnSkillInput>))]
public enum ColumnSkillInput
{
    /// <summary>No argument.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>The number of the card's pull request.</summary>
    [JsonStringEnumMemberName("pull")]
    Pull,

    /// <summary>The card's issue key.</summary>
    [JsonStringEnumMemberName("ticket")]
    Ticket,

    /// <summary>The card's branch.</summary>
    [JsonStringEnumMemberName("branch")]
    Branch,

    /// <summary>An output an earlier skill reported.</summary>
    [JsonStringEnumMemberName("path")]
    Path,
}
