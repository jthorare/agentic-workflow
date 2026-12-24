using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>
/// 'sindri remote connect &lt;ssh host&gt;' (REQ-23): asks ssh what the name means, takes the host's keeper lock, then keeps the tunnel until the caller cancels or
/// something needs the person. A second connect to the same host is refused (SND-REMOTE-019). The entry says that the host is down only after its ssh is closed.
/// </summary>
internal sealed class ConnectRemoteHostService(IHostTunnel tunnel, ISshResolver ssh, IRemoteHostStore store, ITunnelWatcher watcher, ITunnelProcesses processes, TimeProvider clock)
    : IService<ConnectRemoteHostRequest, ConnectRemoteHostResponse>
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

        Result<SshResolved> resolved;
        try
        {
            resolved = await ssh.Resolve(host.Value, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new ConnectRemoteHostResponse(host.Value.Value, TunnelPhase.Disconnected, Code: null, Reason: null);
        }

        var held = resolved.IsError ? resolved.Error : store.Hold(host.Value);
        if (held.IsError)
        {
            return held.Error;
        }

        using var hold = held.Value;
        if (hold is null)
        {
            return SindriErrors.HostBusy.With($"another 'sindri remote connect {host.Value}' keeps this host's tunnel (fix: 'sindri remote disconnect {host.Value}' ends it)");
        }

        var entry = Adopt(host.Value, resolved.Value);
        if (entry.IsError)
        {
            return entry.Error;
        }

        var why = await tunnel.Keep(entry.Value, resolved.Value, request.DeviceName, request.Pair, cancellationToken).ConfigureAwait(false);
        return await End(host.Value, entry.Value, why).ConfigureAwait(false);
    }

    // This connect holds the lock, so no other one lives. A killed one may have left its control record, which names a tunnel that is gone.
    private Result<RemoteHostEntry> Adopt(SshHost host, SshResolved to)
    {
        var found = store.Find(host);
        if (found.IsError)
        {
            return found.Error;
        }

        _ = store.Publish(host, endpoint: null);
        var entry = found.Value ?? new RemoteHostEntry(host.Value, TunnelPhase.Connecting, clock.GetUtcNow());
        return entry with { Keeper = processes.Self(), Target = Shown(to) };
    }

    private async ValueTask<ConnectRemoteHostResponse> End(SshHost host, RemoteHostEntry began, Error? why)
    {
        var phase = why is null ? TunnelPhase.Disconnected : TunnelPhase.NeedsYou;
        var last = store.Find(host) is { IsSuccess: true, Value: { } kept } ? kept : began;
        _ = store.Save(last with { Phase = phase, Keeper = null, Code = why?.Code, Reason = why?.Message, ChangedAt = clock.GetUtcNow() });
        await watcher.Tell(new TunnelStatus(host.Value, phase, LocalPort: null, why?.Code, why?.Message), CancellationToken.None).ConfigureAwait(false);
        return new ConnectRemoteHostResponse(host.Value, phase, why?.Code, why?.Message);
    }

    private static string Shown(SshResolved to) =>
        (to.User.Length > 0 ? to.User + "@" : string.Empty) + to.HostName + (to.Port == 22 ? string.Empty : ":" + to.Port.ToString(CultureInfo.InvariantCulture));
}
