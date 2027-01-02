using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>What a state timeout does when it fires.</summary>
[JsonConverter(typeof(StrictEnumConverter<TimeoutKind>))]
public enum TimeoutKind
{
    /// <summary>It parks the instance.</summary>
    [JsonStringEnumMemberName("parks")]
    Parks = 1,

    /// <summary>It escalates the instance.</summary>
    [JsonStringEnumMemberName("escalates")]
    Escalates = 2,
}
