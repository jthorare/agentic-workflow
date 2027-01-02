using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Why an open PR counts as left behind (D14 open-PR radar). A PR has at most one: the first that holds, in this order.</summary>
[JsonConverter(typeof(StrictEnumConverter<BoardRadar>))]
public enum BoardRadar
{
    /// <summary>Mergeable == false and no activity for an hour.</summary>
    [JsonStringEnumMemberName("conflicts_idle")]
    ConflictsIdle,

    /// <summary>A failing check on the head and no activity for an hour.</summary>
    [JsonStringEnumMemberName("ci_failing_idle")]
    CiFailingIdle,

    /// <summary>Approved, no change requested, no conflict, and no failing or running check: it only needs the merge.</summary>
    [JsonStringEnumMemberName("ready_merge")]
    ReadyMerge,

    /// <summary>A review is requested and none approved yet, with no activity for an hour.</summary>
    [JsonStringEnumMemberName("review_waiting")]
    ReviewWaiting,

    /// <summary>No activity for longer than 'boards.prSync.staleHours'.</summary>
    [JsonStringEnumMemberName("stale_idle")]
    StaleIdle,
}
