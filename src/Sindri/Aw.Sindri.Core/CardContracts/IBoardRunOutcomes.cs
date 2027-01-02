using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>
/// Applies the outcome of a workflow run that a board binding started (issue 5567): with Auto-move on, a run that succeeded moves its card to the
/// binding's outcome column, once. The decision is recorded in the ledger as 'board.binding.settled:&lt;run id&gt;', so a second call for the same
/// run (a Temporal retry of the finish step, the sweep after a restart) changes nothing.
/// </summary>
public interface IBoardRunOutcomes
{
    /// <summary>Settles one ended run. A run that is still going, or that no board binding started, is left alone.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>True when this call moved the card; false when it did not (the reason is in the recorded decision).</returns>
    public ValueTask<Result<bool>> Settle(WorkflowRunId run, CancellationToken cancellationToken);

    /// <summary>Settles every succeeded run in the ledger after the last one this instance looked at: the pass at start and the retry of a failed call.</summary>
    /// <param name="cancellationToken">Stops the pass.</param>
    /// <returns>How many cards this pass moved.</returns>
    public ValueTask<Result<int>> SettleEnded(CancellationToken cancellationToken);
}
