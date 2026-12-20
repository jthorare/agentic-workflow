namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>The host's answer to a consumed pair code.</summary>
/// <param name="DeviceId">The device, as 'sindri remote revoke' takes it.</param>
/// <param name="Token">The device credential; null when the host kept it in a cookie (a page), which a native client never asks for.</param>
internal sealed record PairedWire(string DeviceId, string? Token = null);
