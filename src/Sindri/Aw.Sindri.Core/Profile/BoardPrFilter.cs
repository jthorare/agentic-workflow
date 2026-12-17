using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>Which open PRs a board shows ('boards.prSync.filter').</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BoardPrFilter>))]
public enum BoardPrFilter
{
    /// <summary>The owner's own PRs and the ones local work is bound to.</summary>
    [JsonStringEnumMemberName("mine")]
    Mine,

    /// <summary>Every open PR of the synced repos.</summary>
    [JsonStringEnumMemberName("all")]
    All,
}
