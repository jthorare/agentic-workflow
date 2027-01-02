using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Whether Sindri may merge a board's pull requests on its own (seam B of the work team). The default is ‘Ask’.</summary>
[JsonConverter(typeof(StrictEnumConverter<BoardMergeRule>))]
public enum BoardMergeRule
{
    /// <summary>Ask the owner before each merge.</summary>
    [JsonStringEnumMemberName("ask")]
    Ask,

    /// <summary>Merge alone when review and tests are done.</summary>
    [JsonStringEnumMemberName("alone")]
    Alone,
}
