namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>The part of the host's 'sindri remote status --json' this build reads (docs/sindri/remote.md "What a client reads over ssh"). Other members are ignored.</summary>
/// <param name="Running">Whether the host's Sindri answered.</param>
/// <param name="Enabled">Whether remote access is on; null when Sindri isn't running.</param>
/// <param name="Listening">Whether the remote port is open now.</param>
/// <param name="RemotePort">The port to forward to, or null.</param>
/// <param name="InstallId">The id of that Sindri home, or null.</param>
internal sealed record HostStatusWire(bool Running, bool? Enabled = null, bool Listening = false, int? RemotePort = null, string? InstallId = null);
