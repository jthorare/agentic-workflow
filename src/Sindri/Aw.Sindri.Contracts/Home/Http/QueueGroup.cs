using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>A queue group (API spec §3.6); written in camel case ('waitingOnYou'). <c>QueueGroups.Order</c> holds the groups the queue shows.</summary>
[JsonConverter(typeof(StrictEnumConverter<QueueGroup>))]
public enum QueueGroup
{
    /// <summary>Items that wait on a human: a decision, an answer, a parked instance.</summary>
    [JsonStringEnumMemberName("waitingOnYou")]
    WaitingOnYou,

    /// <summary>Items a human took over.</summary>
    [JsonStringEnumMemberName("withYou")]
    WithYou,

    /// <summary>Parked items, when the queue shows them apart (not in <c>QueueGroups.Order</c>: the owner chose four groups).</summary>
    [JsonStringEnumMemberName("parked")]
    Parked,

    /// <summary>Items an instance is running.</summary>
    [JsonStringEnumMemberName("running")]
    Running,

    /// <summary>New and queued items.</summary>
    [JsonStringEnumMemberName("queued")]
    Queued,
}
