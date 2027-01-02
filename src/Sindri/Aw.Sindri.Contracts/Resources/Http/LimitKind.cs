using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Resources.Http;

/// <summary>Which limit ended a session (sandbox spec §3.3): carried by 'session.ended' when its reason is ‘SessionEndReason.Limit’.</summary>
[JsonConverter(typeof(StrictEnumConverter<LimitKind>))]
public enum LimitKind
{
    /// <summary>The scope's memory ceiling; ‘SessionEnded.Limit’ and ‘SessionEnded.Peak’ are bytes.</summary>
    [JsonStringEnumMemberName("memory")]
    Memory,

    /// <summary>The wall clock (suspended time not counted); ‘SessionEnded.Limit’ and ‘SessionEnded.Peak’ are seconds.</summary>
    [JsonStringEnumMemberName("wall")]
    Wall,
}
