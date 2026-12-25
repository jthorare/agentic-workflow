using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.GetWorkflowRun;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The one wait behind the route and the tool (issue 6379): a Sindri that stops ends it with 'call again', never with an error that reads as a failed run.</summary>
internal static class WorkflowWaits
{
    internal static async ValueTask<Result<WaitForWorkflowRunResponse>> UntilStop(Func<CancellationToken, ValueTask<Result<WaitForWorkflowRunResponse>>> wait, IHostApplicationLifetime? lifetime,
        WorkflowRunId run, CancellationToken cancellationToken)
    {
        var stopping = lifetime?.ApplicationStopping ?? CancellationToken.None;
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopping);
        try
        {
            var answer = await wait(either.Token).ConfigureAwait(false);
            return answer.IsError && stopping.IsCancellationRequested ? CallAgain(run) : answer;   // why: a store that closes under the wait is the stop, not the run
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            return CallAgain(run);
        }
    }

    private static WaitForWorkflowRunResponse CallAgain(WorkflowRunId run) =>
        WaitForWorkflowRunResponse.CallAgain(run, WaitForWorkflowRunResponse.Stopping, waitedSeconds: 0);
}
