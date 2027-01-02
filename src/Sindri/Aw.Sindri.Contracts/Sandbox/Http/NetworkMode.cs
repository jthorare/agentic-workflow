using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Sandbox.Http;

/// <summary>Whether the network allowlist is enforced or in learn mode (owner decision Q13).</summary>
[JsonConverter(typeof(StrictEnumConverter<NetworkMode>))]
public enum NetworkMode
{
    /// <summary>Only the allowlisted host groups are reachable.</summary>
    [JsonStringEnumMemberName("enforce")]
    Enforce,

    /// <summary>Every host is allowed and recorded, for a bounded first period.</summary>
    [JsonStringEnumMemberName("learn")]
    Learn,
}
