using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Starts the Centralized Mate, or replaces the one that runs (Boards PR 8). Stops any prior Rex or tmux session,
/// ensures the forwarder listens, then starts the agent with its dedicated orchestrator registration.
/// Restarts run one at a time for the whole process. A request that ends while it waits for its turn stops nothing; from the stop of the old Mate on,
/// the restart runs to its end (<see cref="RestartMateRun"/>).
/// </summary>
internal sealed class RestartMateService(ISessionHost host, ISessionPanes panes, IMateForwarder forwarder, IMateStarter starter, ICallerContextAccessor callers, RestartMateRun run, IMateRexHost? rexHost = null) : IService<RestartMateRequest, MateStatus>
{
    private static readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async ValueTask<Result<MateStatus>> Handle(RestartMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("starting the Mate needs a caller");
        }

        await _oneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // why: read inside the turn, so a start that waited behind another one sees the Mate that one made
            if (request.OnlyIfStopped)
            {
                var there = await MateStanding.ReadForStart(host, panes, forwarder, rexHost, cancellationToken).ConfigureAwait(false);
                if (there.IsError)
                {
                    return there.Error;
                }

                if (!string.Equals(there.Value.State, "stopped", StringComparison.Ordinal))
                {
                    return there.Value.SeenBy(caller);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            return run.For(caller, await run.ToTheEnd(Replace).ConfigureAwait(false));
        }
        finally
        {
            _ = _oneAtATime.Release();
        }
    }

    private async ValueTask<Result<MateStatus>> Replace(CancellationToken cancellationToken)
    {
        if (rexHost is not null)
        {
            await rexHost.Stop(cancellationToken).ConfigureAwait(false);
        }

        var session = new HostRef(HostKind.Tmux, MateSession.Name);
        if (await host.Exists(session, cancellationToken).ConfigureAwait(false))
        {
            _ = await host.Stop(session, cancellationToken).ConfigureAwait(false);
        }

        var port = await forwarder.EnsureStarted(cancellationToken).ConfigureAwait(false);
        if (port.IsError)
        {
            return port.Error;
        }

        var started = await starter.Start(port.Value, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return started.Error;
        }

        if (rexHost is not null && await rexHost.Find(cancellationToken).ConfigureAwait(false) is { } rexBlock)
        {
            return new MateStatus("running", MateSession.Name, port.Value, "rex", $"rex focus -s {rexBlock.Session} -b {rexBlock.Block}", rexBlock.Block);
        }

        return new MateStatus("running", MateSession.Name, port.Value, panes.Socket, string.Join(' ', host.AttachArgv(started.Value)));
    }
}
