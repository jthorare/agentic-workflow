using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Reviews.Http;

/// <summary>A row's CI roll-up (PR review page spec §6.1).</summary>
[JsonConverter(typeof(StrictEnumConverter<ReviewCi>))]
public enum ReviewCi
{
    /// <summary>No run on the head.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>Every run on the head completed without a failure.</summary>
    [JsonStringEnumMemberName("pass")]
    Pass,

    /// <summary>A run on the head failed.</summary>
    [JsonStringEnumMemberName("fail")]
    Fail,

    /// <summary>A run on the head has not completed.</summary>
    [JsonStringEnumMemberName("running")]
    Running,

    /// <summary>Nobody has read CI on the PR's head commit yet. Only a row says it; a stored summary never does.</summary>
    [JsonStringEnumMemberName("notRead")]
    NotRead,

    /// <summary>No run on the head failed or still runs, and at least one was cancelled: that check ran nothing to the end, so the head neither failed nor passed (#6883).</summary>
    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}
