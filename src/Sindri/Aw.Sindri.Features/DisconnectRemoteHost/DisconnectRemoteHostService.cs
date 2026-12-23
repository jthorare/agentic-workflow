using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.DisconnectRemoteHost;

/// <summary>
/// 'sindri remote disconnect' (tunnel design 8). It asks the recorded keeper to end (SIGTERM, which that keeper answers by ending its own ssh), then waits for the
/// host's lock. Only with the lock in hand, so with no keeper alive, does it write the entry. The keeper is found by its recorded pid and
/// start time, never by name. An ssh of a killed keeper ends by itself: it reads a pipe that keeper held.
/// </summary>
internal sealed class DisconnectRemoteHostService(IRemoteHostStore store, ITunnelProcesses processes, TimeProvider clock) : IService<DisconnectRemoteHostRequest, DisconnectRemoteHostResponse>
{
    internal static readonly TimeSpan KeeperWait = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(200);

    /// <inheritdoc />
    public async ValueTask<Result<DisconnectRemoteHostResponse>> Handle(DisconnectRemoteHostRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var host = SshHost.Parse(request.Host);
        if (host.IsError)
        {
            return host.Error;
        }

        var found = store.Find(host.Value);
        if (found.IsError || found.Value is null)
        {
            return found.IsError ? found.Error : SindriErrors.HostUnknown.With($"'{host.Value}' was never connected from this machine ('sindri remote list' shows the hosts)");
        }

        var asked = found.Value.Keeper is { } keeper && processes.Alive(keeper) && processes.Stop(keeper);
        var held = await Hold(host.Value, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        using (held.Value)
        {
            return Settle(host.Value, request.Forget, asked);
        }
    }

    private async ValueTask<Result<IDisposable>> Hold(SshHost host, CancellationToken cancellationToken)
    {
        var began = clock.GetTimestamp();
        while (true)
        {
            var held = store.Hold(host);
            if (held.IsError)
            {
                return held.Error;
            }

            if (held.Value is { } hold)
            {
                return Results.Success(hold);
            }

            if (clock.GetElapsedTime(began) >= KeeperWait)
            {
                return SindriErrors.HostBusy.With($"the 'sindri remote connect {host}' that keeps this tunnel didn't end within 10 s (fix: end that command yourself, then run this again)");
            }

            await Task.Delay(_poll, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    // Under the lock: no keeper lives.
    private Result<DisconnectRemoteHostResponse> Settle(SshHost host, bool forget, bool asked)
    {
        var found = store.Find(host);
        if (found.IsError)
        {
            return found.Error;
        }

        _ = store.Publish(host, endpoint: null);
        var written = forget || found.Value is null
            ? store.Forget(host)
            : store.Save(found.Value with { Phase = TunnelPhase.Disconnected, Keeper = null, Code = null, Reason = null, ChangedAt = clock.GetUtcNow() });
        return written.IsError ? written.Error : new DisconnectRemoteHostResponse(host.Value, asked, forget);
    }
}
