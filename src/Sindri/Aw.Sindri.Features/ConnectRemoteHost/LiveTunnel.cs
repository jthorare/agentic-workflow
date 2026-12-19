using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>A tunnel that answered as this device: the running ssh, its local port, who the host said it is, and the token it accepted.</summary>
/// <param name="Process">The ssh process; disposing the tunnel ends it.</param>
/// <param name="LocalPort">The forward's local port.</param>
/// <param name="Host">The host's pid and epoch.</param>
/// <param name="Token">This machine's device token.</param>
internal sealed record LiveTunnel(ITunnelProcess Process, int LocalPort, Ping Host, DeviceToken Token) : IAsyncDisposable
{
    /// <summary>Gets the device and when it paired, when this dial paired; null when it used the stored token.</summary>
    internal (string Device, DateTimeOffset At)? Paired { get; init; }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => Process.DisposeAsync();
}
