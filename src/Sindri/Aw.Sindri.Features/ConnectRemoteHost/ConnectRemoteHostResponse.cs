using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>How a keeper ended. It never ends connected: a cancel leaves the host disconnected, anything else needs the person.</summary>
/// <param name="Host">The ssh host.</param>
/// <param name="Phase">Disconnected after a cancel; NeedsYou when it stopped on something the person must fix.</param>
/// <param name="Code">The error code behind NeedsYou, else null.</param>
/// <param name="Reason">That error's text, else null.</param>
public sealed record ConnectRemoteHostResponse(string Host, TunnelPhase Phase, string? Code, string? Reason);
