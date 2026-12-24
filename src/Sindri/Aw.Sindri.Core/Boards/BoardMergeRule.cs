using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>Whether Sindri may merge a board's pull requests on its own (seam B of the work team). The default is <see cref="Ask"/>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BoardMergeRule>))]
public enum BoardMergeRule
{
    /// <summary>Ask the owner before each merge.</summary>
    [JsonStringEnumMemberName("ask")]
    Ask,

    /// <summary>Merge alone when review and tests are done.</summary>
    [JsonStringEnumMemberName("alone")]
    Alone,
}
