using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Contracts.Resources.Http;

/// <summary>Which limit ended a session (sandbox spec §3.3): carried by 'session.ended' when its reason is <c>SessionEndReason.Limit</c>.</summary>
[JsonConverter(typeof(StrictEnumConverter<LimitKind>))]
public enum LimitKind
{
    /// <summary>The scope's memory ceiling; <c>SessionEnded.Limit</c> and <c>SessionEnded.Peak</c> are bytes.</summary>
    [JsonStringEnumMemberName("memory")]
    Memory,

    /// <summary>The wall clock (suspended time not counted); <c>SessionEnded.Limit</c> and <c>SessionEnded.Peak</c> are seconds.</summary>
    [JsonStringEnumMemberName("wall")]
    Wall,
}
