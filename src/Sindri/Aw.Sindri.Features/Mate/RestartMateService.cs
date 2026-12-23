using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Starts the Centralized Mate, or replaces the one that runs (Boards PR 8). Stops any prior Rex or tmux session,
/// ensures the forwarder listens, then starts the agent with its dedicated orchestrator registration.
/// Restarts run one at a time for the whole process.
/// </summary>
internal sealed class RestartMateService(MateSeat seat, IMateForwarder forwarder, IMateStarter starter, ICallerContextAccessor callers) : IService<RestartMateRequest, MateStatus>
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
        await seat.Stop(cancellationToken).ConfigureAwait(false);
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

        return seat.Status(await seat.Find(cancellationToken).ConfigureAwait(false), port.Value);
    }
}
