using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>The engine's singleton <see cref="ICardStepSeat"/>: each claim goes through a scope of its own, as <see cref="ScopedBoardWakePort"/> does.</summary>
/// <param name="inScope">Claims through a scoped <see cref="CardStepSeat"/>.</param>
/// <param name="seats">The seats this process remembers.</param>
internal sealed class ScopedCardStepSeat(Func<WorkflowRunId, LaunchId, bool, CancellationToken, ValueTask<Result<string?>>> inScope, CardStepSeats seats) : ICardStepSeat
{
    public ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => inScope(run, step, false, cancellationToken);

    public ValueTask<Result<string?>> ClaimHeld(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => inScope(run, step, true, cancellationToken);

    public void Release(LaunchId step) => seats.Release(step);
}
