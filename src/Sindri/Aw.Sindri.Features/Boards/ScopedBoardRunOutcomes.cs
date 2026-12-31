using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>The engine's and the host's singleton <see cref="IBoardRunOutcomes"/>: <see cref="BoardRunOutcomes"/> is scoped like the card writer, so the registration lambda opens a scope per call (ARCH-DI-001).</summary>
/// <param name="settle">Settles one run through a scoped <see cref="BoardRunOutcomes"/>.</param>
/// <param name="settleEnded">Runs the pass through a scoped <see cref="BoardRunOutcomes"/>.</param>
internal sealed class ScopedBoardRunOutcomes(
    Func<WorkflowRunId, CancellationToken, ValueTask<Result<bool>>> settle,
    Func<CancellationToken, ValueTask<Result<int>>> settleEnded) : IBoardRunOutcomes
{
    public ValueTask<Result<bool>> Settle(WorkflowRunId run, CancellationToken cancellationToken) => settle(run, cancellationToken);

    public ValueTask<Result<int>> SettleEnded(CancellationToken cancellationToken) => settleEnded(cancellationToken);
}
