using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>What the finish of a run does beside its own status and events. Every step is best effort: one that fails is logged and never makes the finish retry.</summary>
/// <param name="items">Repairs the item links of the run (issue 2588).</param>
/// <param name="boards">Moves the board card of a run that succeeded (Auto-move, issue 5567).</param>
/// <param name="answers">Starts the re-run an answer of a run that succeeded asks for (issue 6370); null does nothing.</param>
internal sealed class GraphRunAftermath(GraphRunItemRepair items, GraphRunBoardOutcome boards, GraphRunAnswerRerun? answers = null)
{
    /// <summary>Runs the steps of a run that ended; never throws, except to cancel.</summary>
    /// <param name="run">The run.</param>
    /// <param name="status">The status it ended with.</param>
    /// <param name="cancellationToken">Cancels the steps.</param>
    /// <returns>Completes when every step ended or failed.</returns>
    public async Task AfterFinish(WorkflowRunId run, WorkflowRunStatus status, CancellationToken cancellationToken)
    {
        await items.AfterFinish(run, cancellationToken).ConfigureAwait(false);
        if (status == WorkflowRunStatus.Succeeded)
        {
            await boards.AfterSuccess(run, cancellationToken).ConfigureAwait(false);
            if (answers is not null)
            {
                await answers.AfterSuccess(run, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
