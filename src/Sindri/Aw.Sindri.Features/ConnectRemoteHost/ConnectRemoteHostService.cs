using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>
/// 'sindri remote connect &lt;ssh host&gt;' (REQ-23): takes the host's keeper lock, checks that ssh can resolve the host, then keeps the tunnel until the caller
/// cancels. A second connect to the same host is refused (SND-REMOTE-019), so one host never has two ssh forwards fighting for its port and its entry.
/// </summary>
internal sealed class ConnectRemoteHostService(HostDialer dialer, IRemoteHostShell shell, KeeperPorts ports) : IService<ConnectRemoteHostRequest, ConnectRemoteHostResponse>
{
    /// <inheritdoc />
    public async ValueTask<Result<ConnectRemoteHostResponse>> Handle(ConnectRemoteHostRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var host = SshHost.Parse(request.Host);
        if (host.IsError)
        {
            return host.Error;
        }

        var resolved = await shell.Resolve(host.Value, cancellationToken).ConfigureAwait(false);
        if (resolved.IsError)
        {
            return resolved.Error;
        }

        var held = ports.Store.Hold(host.Value);
        if (held.IsError)
        {
            return held.Error;
        }

        using var hold = held.Value;
        return hold is null
            ? SindriErrors.HostBusy.With($"another 'sindri remote connect {host.Value}' keeps this host's tunnel (fix: 'sindri remote disconnect {host.Value}' ends it)")
            : await new TunnelKeeper(dialer, ports, host.Value, request.DeviceName) { Target = Shown(resolved.Value), MayPair = request.Pair }.Run(cancellationToken).ConfigureAwait(false);
    }

    private static string Shown(SshResolved to) =>
        (to.User.Length > 0 ? to.User + "@" : string.Empty) + to.HostName + (to.Port == 22 ? string.Empty : ":" + to.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
