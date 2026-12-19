using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>The outcome of a run that a board binding started (issue 5567). Not built yet.</summary>
internal sealed class BoardRunOutcomes : IBoardRunOutcomes
{
    /// <inheritdoc />
    public ValueTask<Result<bool>> Settle(WorkflowRunId run, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public ValueTask<Result<int>> SettleEnded(CancellationToken cancellationToken) => throw new NotSupportedException();
}
