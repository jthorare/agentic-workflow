using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Starts the Centralized Mate, or replaces the one that runs (Boards PR 8). It resumes the Mate's last conversation when the record names one the agent
/// can resume, and begins a new one when the request asks for that or nothing can be resumed (issue 5966). Starts run one at a time for the whole process
/// (<see cref="MateStartGate"/>). A request that ends while it waits for its turn stops nothing; from the stop of the old Mate on, the start runs to its
/// end (<see cref="RestartMateRun"/>).
/// </summary>
internal sealed class RestartMateService(MateRunner runner, MateSeat seat, IMateForwarder forwarder, ICallerContextAccessor callers, RestartMateRun run) : IService<RestartMateRequest, MateStatus>
{
    public async ValueTask<Result<MateStatus>> Handle(RestartMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("starting the Mate needs a caller");
        }

        await MateStartGate.One.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // why: read inside the turn, so a start that waited behind another one sees the Mate that one made
            if (request.OnlyIfStopped)
            {
                if (await seat.Confirm(cancellationToken).ConfigureAwait(false) is not { } there)
                {
                    return SindriErrors.MateStandingUnknown.With("Sindri can't tell right now whether the Mate is running. Nothing was started or stopped. Try again.");
                }

                if (there.Alive)
                {
                    return seat.Status(there, forwarder.Port).SeenBy(caller);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            var resume = request.Fresh ? null : runner.Last();
            return run.For(caller, await run.ToTheEnd(ending => runner.Replace(resume, ending)).ConfigureAwait(false));
        }
        finally
        {
            _ = MateStartGate.One.Release();
        }
    }
}
