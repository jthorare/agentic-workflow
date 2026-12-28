namespace Aw.RemoteLink.Features.Answers;

/// <summary>The part of 'sindri remote status --json' the link reads. Other fields of the answer are ignored.</summary>
/// <param name="Running">True when Sindri runs. Required: an object without it is not a status, and reading it as "not running" would offer a start.</param>
/// <param name="Enabled">True when remote access is on; null when Sindri isn't running.</param>
/// <param name="Listening">True when its remote port is open.</param>
/// <param name="ClosedReason">Why remote access is on but not listening, or null.</param>
/// <param name="RemotePort">The remote port, or null.</param>
/// <param name="InstallId">The install id text, or null.</param>
/// <param name="ClosedCode">The error code of why it is not listening, or null; an older Sindri sends none.</param>
internal sealed record StatusWire(bool Running, bool? Enabled = null, bool Listening = false, string? ClosedReason = null, int? RemotePort = null, string? InstallId = null, string? ClosedCode = null);
