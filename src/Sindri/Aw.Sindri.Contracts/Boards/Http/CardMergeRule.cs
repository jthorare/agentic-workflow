using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Json;
using Aw.Sindri.Contracts.Projects.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One card's own say on merging (seam B of the work team); it wins over the board's. The default is <c>Inherit</c>.</summary>
[JsonConverter(typeof(StrictEnumConverter<CardMergeRule>))]
public enum CardMergeRule
{
    /// <summary>The board's permission holds.</summary>
    [JsonStringEnumMemberName("inherit")]
    Inherit,

    /// <summary>Ask the owner before the merge.</summary>
    [JsonStringEnumMemberName("ask")]
    Ask,

    /// <summary>Merge alone when review and tests are done.</summary>
    [JsonStringEnumMemberName("alone")]
    Alone,
}
