namespace Aw.RemoteLink.Core;

/// <summary>What <c>sindri remote status --json</c> on the computer says: the part the link needs.</summary>
/// <param name="Enabled">True when remote access is on; null when Sindri isn't running.</param>
/// <param name="Running">True when Sindri runs there.</param>
/// <param name="Listening">True when its remote port is open now.</param>
/// <param name="RemotePort">The loopback port of its remote listener, or null.</param>
/// <param name="Install">The install id of that Sindri home, or null when it named none or an unreadable one.</param>
public sealed record SindriStatus(bool? Enabled, bool Running, bool Listening, int? RemotePort, InstallId? Install);
