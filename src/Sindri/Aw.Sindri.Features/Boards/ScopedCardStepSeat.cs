using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>The engine's singleton <see cref="ICardStepSeat"/>: each claim goes through a scope of its own, as <see cref="ScopedBoardWakePort"/> does.</summary>
/// <param name="inScope">Claims through a scoped <see cref="CardStepSeat"/>.</param>
internal sealed class ScopedCardStepSeat(Func<WorkflowRunId, LaunchId, CancellationToken, ValueTask<Result<string?>>> inScope) : ICardStepSeat
{
    public ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => inScope(run, step, cancellationToken);
}
