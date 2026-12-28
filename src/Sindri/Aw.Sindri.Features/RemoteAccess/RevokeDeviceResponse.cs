namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>The device as revoked.</summary>
/// <param name="Device">The device.</param>
/// <param name="Closed">How many of its open connections were ended.</param>
internal sealed record RevokeDeviceResponse(RemoteDeviceView Device, int Closed);
