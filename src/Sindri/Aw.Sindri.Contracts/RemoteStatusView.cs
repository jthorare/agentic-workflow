namespace Aw.Sindri.Contracts;

/// <summary>Where remote access stands (GET /sindri/remote), the fields the Settings card draws.</summary>
/// <param name="Enabled">Whether remote access is on.</param>
/// <param name="Listening">Whether the remote port is open now.</param>
/// <param name="ClosedReason">Why the port is closed while remote access is on, or null.</param>
/// <param name="RemotePort">The remote port on 127.0.0.1.</param>
/// <param name="Tunnel">The ssh command that opens the tunnel by hand.</param>
/// <param name="Devices">Every paired device, revoked ones too.</param>
/// <param name="Sleep">"kept-awake", "switched-off", "on-battery" or "no-tool"; null while the port is closed, off, or from a Sindri that does not say.</param>
public sealed record RemoteStatusView(
    bool Enabled,
    bool Listening,
    string? ClosedReason,
    int RemotePort,
    string Tunnel,
    IReadOnlyList<RemoteDeviceRowView> Devices,
    string? Sleep = null);
