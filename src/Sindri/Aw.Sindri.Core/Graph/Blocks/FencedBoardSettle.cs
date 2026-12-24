using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The test version of <see cref="IBoardSettlePort"/> (boards spec REQ-10): a test run removes no worktree and moves no card.</summary>
/// <param name="live">The live port.</param>
internal sealed class FencedBoardSettle(IBoardSettlePort live) : IBoardSettlePort
{
    public ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken)
    {
        if (!GraphTestRecorder.Active)
        {
            return live.Settle(run, card, cancellationToken);
        }

        GraphTestRecorder.Record($"would have: settle card '{card.Value}' (remove its worktrees, move it to the last column)");
        return ValueTask.FromResult<Result<BoardSettled>>(new BoardSettled(card, "Done", [], Changed: false));
    }

    public ValueTask<Result<BoardSettled?>> SettleByPr(WorkflowRunId run, string pr, CancellationToken cancellationToken)
    {
        if (!GraphTestRecorder.Active)
        {
            return live.SettleByPr(run, pr, cancellationToken);
        }

        GraphTestRecorder.Record($"would have: settle card for PR '{pr}' (remove its worktrees, move it to the last column)");
        return ValueTask.FromResult(Results.Success<BoardSettled?>(value: null));
    }
}
