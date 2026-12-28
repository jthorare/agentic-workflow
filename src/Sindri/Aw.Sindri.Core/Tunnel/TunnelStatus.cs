using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>One change of a host's tunnel, as the keeper reports it.</summary>
/// <param name="Host">The ssh host.</param>
/// <param name="Phase">Where the tunnel stands.</param>
/// <param name="LocalPort">The loopback port while connected, else null.</param>
/// <param name="Code">The error code behind a reconnect or a stop, else null.</param>
/// <param name="Reason">That error's text (ssh's own stderr reason, or the one command that fixes it), else null.</param>
public sealed record TunnelStatus(string Host, TunnelPhase Phase, int? LocalPort, string? Code, string? Reason)
{
    /// <summary>Gets a value indicating whether this change only says that Sindri on the host is still starting. The JSON output leaves such a change out.</summary>
    [JsonIgnore]
    public bool SindriStarting { get; init; }
}
