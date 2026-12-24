namespace Aw.RemoteLink.Core;

/// <summary>What this phone paired with: the install it paired with and the device id that install gave it.</summary>
/// <param name="Install">The install id the credential belongs to.</param>
/// <param name="Device">The device id.</param>
public sealed record PairedInstall(InstallId Install, DeviceId Device);
