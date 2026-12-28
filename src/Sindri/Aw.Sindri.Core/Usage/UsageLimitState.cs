using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Usage;

/// <summary>Whether what is left of a provider is known.</summary>
[JsonConverter(typeof(StrictEnumConverter<UsageLimitState>))]
public enum UsageLimitState
{
    /// <summary>A figure was read.</summary>
    [JsonStringEnumMemberName("ok")]
    Ok = 1,

    /// <summary>The provider has written no figure on this computer.</summary>
    [JsonStringEnumMemberName("missing")]
    Missing,

    /// <summary>What it wrote can't be read.</summary>
    [JsonStringEnumMemberName("unreadable")]
    Unreadable,
}
