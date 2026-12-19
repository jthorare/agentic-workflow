using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>
/// One host's keeper, for one 'sindri remote connect' (tunnel design 6 to 8). It holds the host's lock the whole time, so it is the only writer of the host's
/// entry and the only owner of its ssh. Every way out of <see cref="Run"/> (a cancel, an error only the person can fix, an exception) ends the ssh it started
/// before the entry says the host is down: the ssh is disposed where it was created, never looked up.
/// </summary>
internal sealed class TunnelKeeper(HostDialer dialer, KeeperPorts ports, SshHost host, string deviceName)
{
    private RemoteHostEntry _entry = new(host.Value, TunnelPhase.Connecting, ports.Clock.GetUtcNow());
    private bool _everConnected;

    /// <summary>Gets a value indicating whether a person asked for this connect, so its first dial may pair.</summary>
    internal bool MayPair { get; init; } = true;
    private int _attempt;

    /// <summary>Gets what ssh resolves the host to, for the entry.</summary>
    internal string? Target { get; init; }

    /// <summary>Keeps the tunnel until the token is cancelled or something needs the person.</summary>
    /// <param name="cancellationToken">The caller's stop: Ctrl-C, SIGTERM from 'remote disconnect', or the app closing.</param>
    /// <returns>How it ended.</returns>
    internal async Task<Result<ConnectRemoteHostResponse>> Run(CancellationToken cancellationToken)
    {
        if (Adopt() is { } unreadable)
        {
            return unreadable;
        }

        try
        {
            await Report(TunnelPhase.Connecting, port: null, why: null, cancellationToken).ConfigureAwait(false);
            while (true)
            {
                var ended = await Once(cancellationToken).ConfigureAwait(false);
                if (!TunnelRules.Retries(ended, _everConnected))
                {
                    return await End(TunnelPhase.NeedsYou, ended).ConfigureAwait(false);
                }

                await Report(TunnelPhase.Reconnecting, port: null, ended, cancellationToken).ConfigureAwait(false);
                _attempt++;
                await Task.Delay(TunnelRules.Backoff(_attempt), ports.Clock, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return await End(TunnelPhase.Disconnected, why: null).ConfigureAwait(false);
        }
    }

    // The entry a dead keeper left may name an ssh that outlived it (a SIGKILL). This keeper holds the lock, so no live keeper owns that ssh: end it.
    private Error? Adopt()
    {
        var found = ports.Store.Find(host);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is { } old)
        {
            if (old.Ssh is { } left && ports.Processes.Alive(left))
            {
                _ = ports.Processes.Stop(left);
            }

            _entry = old with { Ssh = null };
        }

        _entry = _entry with { Keeper = ports.Processes.Self(), Target = Target ?? _entry.Target };
        _ = ports.Store.Publish(host, endpoint: null);   // a killed keeper's control record would name a tunnel that is gone (TLA+ RemoteTunnel, CleanEndLeavesNoPublish)
        return null;
    }

    // One dial and, when it works, the watch over it. Returns the error that ended it; the ssh is gone when it returns.
    private async ValueTask<Error> Once(CancellationToken cancellationToken)
    {
        try
        {
            var dialed = await dialer.Dial(host, new DialPlan(_entry.LocalPort, deviceName) { MayPair = MayPair && !_everConnected, Known = _entry.Install }, Started, cancellationToken).ConfigureAwait(false);
            if (dialed.IsError)
            {
                return dialed.Error;
            }

            var live = dialed.Value;
            await using (live.ConfigureAwait(false))
            {
                return await Watch(live, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _entry = _entry with { Ssh = null };
        }
    }

    // Recorded the moment ssh starts: if this keeper is killed outright, the next one (or 'remote disconnect') finds the ssh by this mark.
    private void Started(ProcessMark ssh)
    {
        _entry = _entry with { Ssh = ssh };
        _ = ports.Store.Save(_entry);
    }

    private async ValueTask<Error> Watch(LiveTunnel live, CancellationToken cancellationToken)
    {
        _everConnected = true;   // the backoff starts over only after this watch's first good probe: a tunnel that drops at once must not redial every second for ever
        Remember(live);
        var shown = live.Host;
        try
        {
            _ = ports.Store.Publish(host, Endpoint(live.LocalPort, shown));
            await Report(TunnelPhase.Connected, live.LocalPort, why: null, cancellationToken).ConfigureAwait(false);
            var failures = 0;
            while (true)
            {
                if (await SshExitedWithin(live, TunnelRules.ProbeEvery, cancellationToken).ConfigureAwait(false))
                {
                    return TunnelRules.SshFailure(host, live.Process.Said());
                }

                var who = await Probe(live, cancellationToken).ConfigureAwait(false);
                if (who.IsError && (Final(who.Error) || ++failures >= TunnelRules.ProbeFailures))
                {
                    return who.Error;
                }

                if (who.IsSuccess)
                {
                    (failures, _attempt) = (0, 0);
                    shown = Shown(live, shown, who.Value);
                }
            }
        }
        finally
        {
            _ = ports.Store.Publish(host, endpoint: null);
        }
    }

    // What a new pairing and a first connect add to the entry: the device, and the install the credential belongs to.
    private void Remember(LiveTunnel live)
    {
        if (live.Paired is { } paired)
        {
            _entry = _entry with { Device = paired.Device, PairedAt = paired.At, Install = live.InstallId };
        }

        _entry = _entry.Install is null ? _entry with { Install = live.InstallId } : _entry;
    }

    // The host's Sindri may restart behind the same tunnel: the published record follows its new pid and epoch.
    private Ping Shown(LiveTunnel live, Ping shown, Ping now)
    {
        if (now != shown)
        {
            _ = ports.Store.Publish(host, Endpoint(live.LocalPort, now));
        }

        return now;
    }

    // Who answers on the local port must still be the Sindri this dial reached, before the credential is sent: the name may have been repointed meanwhile.
    private async ValueTask<Result<Ping>> Probe(LiveTunnel live, CancellationToken cancellationToken)
    {
        var reached = await ports.Link.Reached(live.LocalPort, cancellationToken).ConfigureAwait(false);
        if (reached is null)
        {
            return SindriErrors.TunnelFailed.With(string.Create(CultureInfo.InvariantCulture, $"nothing answered through the tunnel on 127.0.0.1:{live.LocalPort}"));
        }

        return string.Equals(reached, live.InstallId, StringComparison.Ordinal)
            ? await ports.Link.Check(live.LocalPort, live.Token, cancellationToken).ConfigureAwait(false)
            : SindriErrors.HostChanged.With($"the tunnel to {host} now reaches another Sindri than the one it was made for (fix: 'sindri remote disconnect {host} --forget', then 'sindri remote connect {host}')");
    }

    private static bool Final(Error error) => error.Code == SindriErrors.DeviceRevoked.Code || error.Code == SindriErrors.HostChanged.Code;

    private async ValueTask<bool> SshExitedWithin(LiveTunnel live, TimeSpan wait, CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var tick = Task.Delay(wait, ports.Clock, stop.Token);
        var first = await Task.WhenAny(live.Process.Exited, tick).ConfigureAwait(false);
        if (first == tick)
        {
            await tick.ConfigureAwait(false);   // a cancel surfaces here
            return false;
        }

        await stop.CancelAsync().ConfigureAwait(false);
        return true;
    }

    private static ControlEndpoint Endpoint(int port, Ping who) =>
        new(new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}")), who.Pid, who.Epoch);

    // The last write: no ssh of this keeper runs any more. It can't be cancelled, since the cancel is why it runs.
    private async ValueTask<Result<ConnectRemoteHostResponse>> End(TunnelPhase phase, Error? why)
    {
        _entry = _entry with { Keeper = null, Ssh = null };
        await Report(phase, port: null, why, CancellationToken.None).ConfigureAwait(false);
        return new ConnectRemoteHostResponse(host.Value, phase, why?.Code, why?.Message);
    }

    private async ValueTask Report(TunnelPhase phase, int? port, Error? why, CancellationToken cancellationToken)
    {
        _entry = _entry with { Phase = phase, LocalPort = port ?? _entry.LocalPort, Code = why?.Code, Reason = why?.Message, ChangedAt = ports.Clock.GetUtcNow() };
        _ = ports.Store.Save(_entry);
        await ports.Watcher.Tell(new TunnelStatus(host.Value, phase, phase == TunnelPhase.Connected ? port : null, why?.Code, why?.Message), cancellationToken).ConfigureAwait(false);
    }
}
