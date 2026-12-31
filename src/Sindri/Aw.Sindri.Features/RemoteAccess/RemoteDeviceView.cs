using System.Text.Json.Serialization;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>A paired device as the status shows it: its id, name and times, never its credential.</summary>
/// <param name="Id">The device.</param>
/// <param name="Name">Its name.</param>
/// <param name="PairedAt">When it paired.</param>
/// <param name="LastSeenAt">When it last made a request, or null.</param>
/// <param name="ExpiresAt">When the pairing ends unless the device is used before then: 30 days after its last use.</param>
/// <param name="RevokedAt">When it was revoked, or null.</param>
internal sealed record RemoteDeviceView(DeviceId Id, string Name, DateTimeOffset PairedAt, DateTimeOffset? LastSeenAt, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt)
{
    /// <summary>Gets the actor that made the pair code this device used: who let it in.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PairedBy { get; init; }

    /// <summary>Gets whether the device gets notifications. The address it gave is never shown.</summary>
    public bool Notifications { get; init; }

    internal static RemoteDeviceView From(PairedDevice device) =>
        new(device.Id, device.Name, device.PairedAt, device.LastSeenAt, device.ExpiresAt, device.RevokedAt)
            { PairedBy = device.PairedBy, Notifications = device.Notifications };
}
