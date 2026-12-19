namespace Aw.RemoteLink.Features.Answers;

/// <summary>The part of <c>sindri remote status --json</c> the link reads. Other fields of the answer are ignored.</summary>
/// <param name="Enabled">True when remote access is on; null when Sindri isn't running.</param>
/// <param name="Running">True when Sindri runs.</param>
/// <param name="Listening">True when its remote port is open.</param>
/// <param name="RemotePort">The remote port, or null.</param>
/// <param name="InstallId">The install id text, or null.</param>
internal sealed record StatusWire(bool? Enabled = null, bool Running = false, bool Listening = false, int? RemotePort = null, string? InstallId = null);
