using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>The network rules of a plan (sandbox spec §3.2).</summary>
/// <param name="Mode">Enforce or learn.</param>
/// <param name="Groups">The allowed host groups.</param>
/// <param name="SindriPort">The Sindri port the inside forwarder listens on.</param>
/// <param name="ProxyPort">The egress proxy port the inside forwarder listens on.</param>
/// <param name="NetDir">The short per-launch socket directory on the host.</param>
/// <param name="LearnUntil">When learn mode stops, or null when the plan enforces.</param>
public sealed record PlanNetwork(
    NetworkMode Mode,
    IReadOnlyList<PlanGroup> Groups,
    int SindriPort,
    int ProxyPort,
    string NetDir,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? LearnUntil = null)
{
    /// <summary>The dedicated inference listener for a metered sandbox, otherwise null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? InferencePort { get; init; }

    /// <summary>The upstream that only the metered listener may reach, even during network learning.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? InferenceHost { get; init; }

    /// <summary>True when macOS Seatbelt opens localhost TCP bind/inbound/outbound for an agent's embedded loopback server (Antigravity binds 127.0.0.1:0); external egress stays locked to the proxy.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AllowLoopback { get; init; }

    /// <summary>The remote access port, denied again where <see cref="AllowLoopback"/> opens all of localhost, so a sandbox can't use a pair code there; otherwise null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RemotePort { get; init; }
}
