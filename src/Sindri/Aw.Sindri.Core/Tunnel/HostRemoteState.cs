namespace Aw.Sindri.Core.Tunnel;

/// <summary>What 'sindri remote status --json' on the host says: the part the tunnel needs.</summary>
/// <param name="Enabled">True when remote access is on.</param>
/// <param name="Running">True when the host's Sindri is running.</param>
/// <param name="Listening">True when its remote port is open now.</param>
/// <param name="RemotePort">The loopback port of its remote listener, or null when it has none.</param>
/// <param name="Install">The install id of that Sindri home; the tunnel's far end must answer with the same one. Null when the host didn't say.</param>
public sealed record HostRemoteState(bool Enabled, bool Running, bool Listening, int? RemotePort, string? Install);
