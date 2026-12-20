using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>A tunnel that answered as this device: the running ssh, its local port, who the host said it is, and the token it accepted.</summary>
/// <param name="Process">The ssh process; disposing the tunnel ends it.</param>
/// <param name="LocalPort">The forward's local port.</param>
/// <param name="Host">The host's pid and epoch.</param>
/// <param name="Token">This machine's device token.</param>
/// <param name="InstallId">The install id of the host's Sindri this dial reached; every probe must see the same one.</param>
internal sealed record LiveTunnel(ITunnelProcess Process, int LocalPort, Ping Host, DeviceToken Token, string InstallId) : IAsyncDisposable
{
    /// <summary>Gets the device and when it paired, when this dial paired; null when it used the stored token.</summary>
    internal (string Device, DateTimeOffset At)? Paired { get; init; }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => Process.DisposeAsync();
}
