namespace Aw.RemoteLink.Core;

/// <summary>What <c>POST /app/pair</c> gave this phone.</summary>
/// <param name="Device">The device id.</param>
/// <param name="Credential">The credential.</param>
public sealed record PairedDevice(DeviceId Device, DeviceCredential Credential);
