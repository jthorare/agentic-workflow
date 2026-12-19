using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>
/// One try at a working tunnel (tunnel design 3 to 6): read the host's RemotePort over ssh, start the forward, wait until the host answers through it or ssh
/// exits, pair over the same ssh login when this machine has no token, then ask the host who it is. An ssh it started and can't hand back is ended before it returns.
/// </summary>
internal sealed class HostDialer(IRemoteHostShell shell, ITunnelLink link, ILocalPorts ports, IRemoteHostStore store, TimeProvider clock)
{
    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(250);

    /// <summary>Dials the host.</summary>
    /// <param name="host">The host.</param>
    /// <param name="plan">The last local port and the device name to pair as.</param>
    /// <param name="started">Told the ssh process the moment it starts, so the keeper can record it.</param>
    /// <param name="cancellationToken">Cancels the dial; a started ssh is ended first.</param>
    /// <returns>The live tunnel, or the error the person reads.</returns>
    internal async ValueTask<Result<LiveTunnel>> Dial(SshHost host, DialPlan plan, Action<ProcessMark> started, CancellationToken cancellationToken)
    {
        var remote = await Remote(host, plan.Known, cancellationToken).ConfigureAwait(false);
        if (remote.IsError)
        {
            return remote.Error;
        }

        var local = plan.LastPort is { } last && ports.IsFree(last) ? last : ports.Free();
        var opened = shell.Open(host, new TunnelPorts(local, remote.Value.Port));
        if (opened.IsError)
        {
            return opened.Error;
        }

        var process = opened.Value;
        var kept = false;
        try
        {
            started(process.Mark);
            var live = await Through(host, plan, remote.Value.InstallId, (process, local), cancellationToken).ConfigureAwait(false);
            kept = live.IsSuccess;
            return live;
        }
        finally
        {
            if (!kept)
            {
                await process.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async ValueTask<Result<(int Port, string InstallId)>> Remote(SshHost host, string? known, CancellationToken cancellationToken)
    {
        var status = await shell.Status(host, cancellationToken).ConfigureAwait(false);
        if (status.IsError)
        {
            return status.Error;
        }

        if (!status.Value.Running)
        {
            return SindriErrors.RemoteSindriStopped.With($"Sindri isn't running on {host} (fix: start it there, 'ssh {host} sindri --headless'; Sindri never starts it from here)");
        }

        if (!status.Value.Enabled)
        {
            return SindriErrors.RemoteAccessOff.With($"remote access is off on {host} (fix: run 'sindri remote on' there)");
        }

        if (status.Value is not { Listening: true, RemotePort: { } port })
        {
            return SindriErrors.RemoteSindriStopped.With($"remote access is on on {host}, but its port isn't listening (fix: run 'sindri doctor' there)");
        }

        // No install id, no traffic: nothing could tell this host's Sindri from another program on the port, so no ssh tunnel, no probe and no pair code.
        if (string.IsNullOrEmpty(status.Value.Install))
        {
            return SindriErrors.RemoteAnswerUnreadable.With($"{host} named no install id (fix: update Sindri on {host})");
        }

        // The credential belongs to one install: an alias that now reaches another Sindri never gets it, and nothing pairs.
        return known is not null && !string.Equals(known, status.Value.Install, StringComparison.Ordinal)
            ? Changed(host, known, status.Value.Install)
            : (port, status.Value.Install);
    }

    private static Error Changed(SshHost host, string paired, string now) => SindriErrors.HostChanged.With(
        $"{host} now reaches another Sindri (install {TunnelRules.Clean(now)}) than the one this computer paired with (install {paired}) (fix: 'sindri remote disconnect {host} --forget', then 'sindri remote connect {host}')");

    private async ValueTask<Result<LiveTunnel>> Through(SshHost host, DialPlan plan, string installId, (ITunnelProcess Process, int Port) tunnel, CancellationToken cancellationToken)
    {
        if (await Ready(host, installId, tunnel, cancellationToken).ConfigureAwait(false) is { } notReady)
        {
            return notReady;
        }

        var stored = store.Token(host);
        if (stored.IsError)
        {
            return stored.Error;
        }

        Result<Ping> who = stored.Value is { } kept ? await link.Check(tunnel.Port, kept, cancellationToken).ConfigureAwait(false) : Lost(host);
        if (who.IsSuccess || who.Error.Code != SindriErrors.DeviceRevoked.Code || !plan.MayPair)
        {
            // why: a successful Check ran with the stored credential, so there is one
            return who.IsError ? who.Error : new LiveTunnel(tunnel.Process, tunnel.Port, who.Value, stored.Value!, installId);
        }

        // A person asked for this connect, and Ready just saw the expected install id: only now is a new pairing made (it replaces the lost credential).
        var fresh = await Pair(host, plan.DeviceName, tunnel.Port, cancellationToken).ConfigureAwait(false);
        if (fresh.IsError)
        {
            return fresh.Error;
        }

        var again = await link.Check(tunnel.Port, fresh.Value.Token, cancellationToken).ConfigureAwait(false);
        return again.IsError ? again.Error : new LiveTunnel(tunnel.Process, tunnel.Port, again.Value, fresh.Value.Token, installId) { Paired = (fresh.Value.Device, clock.GetUtcNow()) };
    }

    private static Error Lost(SshHost host) => SindriErrors.DeviceRevoked.With($"this computer isn't paired with {host} (fix: pair by running 'sindri remote connect {host}' yourself)");

    // Ready = ssh is up AND that host's Sindri answers through the forward, raced against ssh exiting (tunnel design 6).
    private async ValueTask<Error?> Ready(SshHost host, string installId, (ITunnelProcess Process, int Port) tunnel, CancellationToken cancellationToken)
    {
        var began = clock.GetTimestamp();
        while (clock.GetElapsedTime(began) < TunnelRules.ReadyWithin)
        {
            if (tunnel.Process.Exited.IsCompleted)
            {
                return TunnelRules.SshFailure(host, tunnel.Process.Said());
            }

            if (await link.Reached(tunnel.Port, cancellationToken).ConfigureAwait(false) is { } reached)
            {
                // The far end must be the Sindri that ssh just talked to: a stale forward or another program on that port is not it.
                // An empty answer is something that is not a Sindri remote port: always a refusal.
                return reached.Length > 0 && string.Equals(reached, installId, StringComparison.Ordinal)
                    ? null
                    : SindriErrors.HostChanged.With($"the tunnel to {host} reached something that is not that host's Sindri (fix: check what listens on its remote port, 'sindri remote status' there, then 'sindri remote disconnect {host} --forget' and connect again)");
            }

            await Task.Delay(_poll, clock, cancellationToken).ConfigureAwait(false);
        }

        // why: ssh runs without ExitOnForwardFailure (a taken port of the person's own LocalForward lines must not end it), so a forward of ours that
        // didn't open shows only here: ssh is still up, nothing answers on our port, and ssh's stderr says why.
        return tunnel.Process.Said() is { Length: > 0 } said
            ? TunnelRules.SshFailure(host, said)
            : SindriErrors.TunnelFailed.With($"the tunnel to {host} didn't answer within 20 s (fix: check 'sindri remote status' on {host})");
    }

    // ssh already proved who the person is, so the code is minted over that login and exchanged through the tunnel (tunnel design 4).
    private async ValueTask<Result<PairedLink>> Pair(SshHost host, string deviceName, int port, CancellationToken cancellationToken)
    {
        var code = await shell.Pair(host, cancellationToken).ConfigureAwait(false);
        if (code.IsError)
        {
            return code.Error;
        }

        var paired = await link.Pair(port, code.Value, deviceName, cancellationToken).ConfigureAwait(false);
        if (paired.IsError)
        {
            return paired.Error;
        }

        var saved = store.SaveToken(host, paired.Value.Token);
        return saved.IsError ? saved.Error : paired.Value;
    }
}
