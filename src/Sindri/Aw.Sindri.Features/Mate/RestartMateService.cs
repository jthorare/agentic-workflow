using Aw.Kernel;
using Aw.Kernel.Registration;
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
[AwUngatedCommand]
internal sealed class RestartMateService(MateRunner runner, MateSeat seat, IMateForwarder forwarder, ICallerContextAccessor callers, RestartMateRun run) : IService<RestartMateRequest, MateStatus>
{
    public async ValueTask<Result<MateStatus>> Handle(RestartMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("starting the Mate needs a caller");
        }

        if (!await run.Turn(cancellationToken).ConfigureAwait(false))
        {
            return run.For(caller, SindriErrors.MateStartFailed.With("an earlier start has not ended yet"));
        }

        var isMine = true;   // the turn; the restart takes it over and gives it back when its work ends, which may be after the answer
        try
        {
            // why: read inside the turn, so a start that waited behind another one sees the Mate that one made
            if (request.OnlyIfStopped && await Standing(caller, cancellationToken).ConfigureAwait(false) is { } standing)
            {
                return standing;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var resume = request.Fresh ? null : runner.Last();
            isMine = false;
            return run.For(caller, await run.ToTheEnd(ending => Replace(resume, ending)).ConfigureAwait(false));
        }
        finally
        {
            if (isMine)
            {
                _ = MateStartGate.One.Release();
            }
        }
    }

    // The answer of a start that may not replace: the Mate that is there, or that nobody can tell. Null when none runs.
    private async ValueTask<Result<MateStatus>?> Standing(CallerContext caller, CancellationToken cancellationToken)
    {
        if (await seat.Confirm(cancellationToken).ConfigureAwait(false) is not { } there)
        {
            return SindriErrors.MateStandingUnknown.With("Sindri can't tell right now whether the Mate is running. Nothing was started or stopped. Try again.");
        }

        if (!there.Alive)
        {
            return null;
        }

        var status = seat.Status(there, forwarder.Port);
        var full = string.Equals(status.State, "running", StringComparison.Ordinal) && runner.Last() is { } record ? status.With(record) : status;
        return Results.Success(full.SeenBy(caller));
    }

    private async ValueTask<Result<MateStatus>> Replace(MateRecord? resume, CancellationToken cancellationToken)
    {
        try
        {
            return await runner.Replace(resume, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = MateStartGate.One.Release();
        }
    }
}
