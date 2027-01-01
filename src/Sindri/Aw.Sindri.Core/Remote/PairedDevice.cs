using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Remote;

/// <summary>One paired device (a 'paired_devices' row). The token is never here: the ledger keeps only its SHA-256.</summary>
/// <param name="Id">The device.</param>
/// <param name="Name">What the person called it when pairing ("Joi's iPhone").</param>
/// <param name="PairedAt">When its pair code was consumed.</param>
/// <param name="LastSeenAt">When it last made an authenticated request, to the minute or so; null when never.</param>
/// <param name="RevokedAt">When the owner revoked it; null while it may connect.</param>
/// <param name="RevokedBy">The actor that revoked it, or null.</param>
public sealed record PairedDevice(DeviceId Id, string Name, DateTimeOffset PairedAt, DateTimeOffset? LastSeenAt, DateTimeOffset? RevokedAt, string? RevokedBy)
{
    /// <summary>Gets the actor that made the pair code this device used ('human:cli', 'session:launch:…'): who let it in.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PairedBy { get; init; }

    /// <summary>Whether Apple invalidated the last registration. Used only by doctor.</summary>
    [JsonIgnore]
    public bool PushExpired { get; init; }

    /// <summary>Gets whether the device gave an address for Apple's notifications. The address itself stays in the store.</summary>
    public bool Notifications { get; init; }

    /// <summary>Gets when the pairing ends unless the device is used before then: <see cref="RemoteSecrets.DeviceIdle"/> after its last use (its pairing, when it was never used).</summary>
    public DateTimeOffset ExpiresAt => (LastSeenAt ?? PairedAt) + RemoteSecrets.DeviceIdle;

    /// <summary>Whether the device may connect at <paramref name="now"/>: it is not revoked and it was used within <see cref="RemoteSecrets.DeviceIdle"/>.</summary>
    /// <param name="now">The time of the request.</param>
    /// <returns>True when it may connect.</returns>
    public bool LiveAt(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;
}
