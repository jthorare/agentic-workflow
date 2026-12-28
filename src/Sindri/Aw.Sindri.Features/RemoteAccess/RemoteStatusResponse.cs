using System.Text.Json.Serialization;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>
/// Where remote access stands (GET /sindri/remote, 'sindri remote status'). A client that runs the command over ssh reads 'enabled', 'running',
/// 'remotePort' and 'installId', then opens its own tunnel to that port.
/// </summary>
/// <param name="Enabled">Whether remote access is on.</param>
/// <param name="Running">Always true in an answer of the control plane; the CLI prints false when nothing answers.</param>
/// <param name="Listening">Whether the remote port is open now.</param>
/// <param name="ClosedReason">Why the port is closed while remote access is on (another program holds it, say); null when it listens, is off, or is still opening.</param>
/// <param name="RemotePort">The remote port on 127.0.0.1.</param>
/// <param name="InstallId">This home's install id, the one the tokenless readiness answer on the remote port also names.</param>
/// <param name="Version">The stamp of the build that answers, or "dev" outside an installed build.</param>
/// <param name="Tunnel">The ssh command for a machine that opens the tunnel by hand (a phone).</param>
/// <param name="Url">The address to open through that tunnel.</param>
/// <param name="Devices">Every paired device, revoked ones too.</param>
internal sealed record RemoteStatusResponse(bool Enabled, bool Running, bool Listening, string? ClosedReason, int RemotePort, string InstallId, string Version, string Tunnel, string Url, IReadOnlyList<RemoteDeviceView> Devices)
{
    internal const string KeptAwake = "kept-awake";
    internal const string SwitchedOff = "switched-off";
    internal const string OnBattery = "on-battery";
    internal const string NoTool = "no-tool";
    internal const string NotHeld = "not-held";

    /// <summary>Gets the error code of a port that is closed only because it is still opening (SND-REMOTE-024); null (omitted) otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ClosedCode { get; init; }

    /// <summary>Gets what idle sleep does while the port is open: "kept-awake", "switched-off", "on-battery", "no-tool" or "not-held"; null (omitted) when the port is closed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Sleep { get; init; }

    /// <summary>Gets how many wrong pair codes the port turned away past its limit of 10 a minute since Sindri started; null (omitted) when none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? WrongCodesRefused { get; init; }
}
