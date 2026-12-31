using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// Settles the card of a run that just succeeded (Auto-move, issue 5567, <see cref="IBoardRunOutcomes"/>). Best effort here: an error, or an exception, is logged and never fails the run's
/// finish. The pass over ended runs settles it a minute later, or at the next serve start.
/// </summary>
/// <param name="outcomes">The settle step; null when the host has none (a test rig), which does nothing.</param>
/// <param name="logger">Where a failed step is logged.</param>
internal sealed partial class GraphRunBoardOutcome(IBoardRunOutcomes? outcomes, ILogger<GraphRunBoardOutcome> logger)
{
    /// <summary>Settles the run's card; never throws, except to cancel.</summary>
    /// <param name="run">The run that succeeded.</param>
    /// <param name="cancellationToken">Cancels the step.</param>
    /// <returns>Completes when the step ended or failed.</returns>
    public async Task AfterSuccess(WorkflowRunId run, CancellationToken cancellationToken)
    {
        if (outcomes is null)
        {
            return;
        }

        try
        {
            var settled = await outcomes.Settle(run, cancellationToken).ConfigureAwait(false);
            if (settled.IsError)
            {
                Failed(logger, run.Value, settled.Error.Message);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)   // boundary: a broken settle step must not fail or retry the run's finish
        {
            Failed(logger, run.Value, e.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auto-move after run {Run} failed: {Detail}; the pass over ended runs tries again within a minute")]
    private static partial void Failed(ILogger logger, string run, string detail);
}
