using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// Starts the re-run an answer of a run that just succeeded asks for (issue 6370, <see cref="IAnswerReruns"/>). Best effort here: an error, or an exception, is logged and never fails the run's
/// finish. The pass over ended runs starts it a minute later, or at the next serve start.
/// </summary>
/// <param name="reruns">The start step; null when the host has none (a test rig), which does nothing.</param>
/// <param name="logger">Where a failed step is logged.</param>
internal sealed partial class GraphRunAnswerRerun(IAnswerReruns? reruns, ILogger<GraphRunAnswerRerun> logger)
{
    /// <summary>Starts what the run's answers ask for; never throws, except to cancel.</summary>
    /// <param name="run">The run that succeeded.</param>
    /// <param name="cancellationToken">Cancels the step.</param>
    /// <returns>Completes when the step ended or failed.</returns>
    public async Task AfterSuccess(WorkflowRunId run, CancellationToken cancellationToken)
    {
        if (reruns is null)
        {
            return;
        }

        try
        {
            var started = await reruns.Start(run, cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                Failed(logger, run.Value, started.Error.Message);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)   // boundary: a broken start must not fail or retry the run's finish
        {
            Failed(logger, run.Value, e.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The re-run asked for by an answer of run {Run} did not start: {Detail}; the pass over ended runs tries again within a minute")]
    private static partial void Failed(ILogger logger, string run, string detail);
}
