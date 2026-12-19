namespace Aw.Sindri.Core.Tunnel;

/// <summary>The host's answer to a consumed pair code.</summary>
/// <param name="Device">The device's name on the host, as 'sindri remote revoke' takes it.</param>
/// <param name="Token">The device token.</param>
public sealed record PairedLink(string Device, DeviceToken Token);
