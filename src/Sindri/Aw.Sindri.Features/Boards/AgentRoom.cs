using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether an agent has usage left (issue 5696).</summary>
[JsonConverter(typeof(StrictEnumConverter<AgentRoom>))]
internal enum AgentRoom
{
    /// <summary>Nothing on this computer says how much is left.</summary>
    [JsonStringEnumMemberName("unknown")]
    Unknown = 1,

    /// <summary>It has usage left.</summary>
    [JsonStringEnumMemberName("yes")]
    Yes,

    /// <summary>It has little left.</summary>
    [JsonStringEnumMemberName("low")]
    Low,

    /// <summary>It has nothing left.</summary>
    [JsonStringEnumMemberName("out")]
    Out,
}
