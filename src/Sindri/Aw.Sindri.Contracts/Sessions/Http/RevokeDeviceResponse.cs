namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>The device as revoked.</summary>
/// <param name="Device">The device.</param>
/// <param name="Closed">How many of its open connections were ended.</param>
public sealed record RevokeDeviceResponse(RemoteDeviceView Device, int Closed);
