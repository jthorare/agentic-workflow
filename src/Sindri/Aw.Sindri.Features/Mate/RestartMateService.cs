using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Starts the Centralized Mate, or replaces the one that runs (Boards PR 8). Order: stop the old session, make sure the forwarder listens, then start the agent
/// (the starter mints a fresh launch secret, so the old one stops working, and gives the agent read tools only through the forwarder).
/// Restarts run one at a time for the whole process: a second one waits for the first, then replaces the session it started. Overlapping, the second would mint over the first's secret,
/// fail on the duplicate tmux name and forget the secret of the session that survives.
/// </summary>
/// <param name="host">The tmux session host.</param>
/// <param name="panes">The tmux socket.</param>
/// <param name="forwarder">The Mate forwarder.</param>
/// <param name="starter">Starts the agent session.</param>
/// <param name="callers">The caller; a start needs one.</param>
internal sealed class RestartMateService(ISessionHost host, ISessionPanes panes, IMateForwarder forwarder, IMateStarter starter, ICallerContextAccessor callers) : IService<RestartMateRequest, MateStatus>
{
    private static readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async ValueTask<Result<MateStatus>> Handle(RestartMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("starting the Mate needs a caller");
        }

        await _oneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Replace(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _oneAtATime.Release();
        }
    }

    private async ValueTask<Result<MateStatus>> Replace(CancellationToken cancellationToken)
    {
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
        return started.IsError
            ? started.Error
            : new MateStatus("running", MateSession.Name, port.Value, panes.Socket, string.Join(' ', host.AttachArgv(started.Value)));
    }
}
