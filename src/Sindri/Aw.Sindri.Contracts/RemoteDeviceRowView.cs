namespace Aw.Sindri.Contracts;

/// <summary>One paired device of GET /sindri/remote.</summary>
/// <param name="Id">The device (dev_…).</param>
/// <param name="Name">The name the device gave itself.</param>
/// <param name="PairedAt">When it paired.</param>
/// <param name="LastSeenAt">When it last made a request, or null.</param>
/// <param name="ExpiresAt">When the pairing ends unless used before then.</param>
/// <param name="RevokedAt">When it was removed, or null.</param>
public sealed record RemoteDeviceRowView(
    string Id,
    string Name,
    DateTimeOffset PairedAt,
    DateTimeOffset? LastSeenAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt);
