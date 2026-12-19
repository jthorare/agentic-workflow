namespace Aw.Sindri.Core.Tunnel;

/// <summary>The two ends of one forward.</summary>
/// <param name="Local">The loopback port on this machine.</param>
/// <param name="Remote">The host's RemotePort, on its loopback.</param>
public sealed record TunnelPorts(int Local, int Remote);
