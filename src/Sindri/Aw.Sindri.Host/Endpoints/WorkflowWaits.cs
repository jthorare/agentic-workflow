using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Features.WaitForWorkflowRun;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The one wait behind the route and the tool (issue 6379): a Sindri that stops ends it with 'call again', never with an error that reads as a failed run.</summary>
internal static class WorkflowWaits
{
    internal static async ValueTask<Result<WaitForWorkflowRunResponse>> Handle(IService<WaitForWorkflowRunRequest, WaitForWorkflowRunResponse> service, IHostApplicationLifetime? lifetime,
        WaitForWorkflowRunRequest request, CancellationToken cancellationToken)
    {
        var stopping = lifetime?.ApplicationStopping ?? CancellationToken.None;
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopping);
        try
        {
            var answer = await service.Handle(request, either.Token).ConfigureAwait(false);
            return answer.IsError && stopping.IsCancellationRequested ? CallAgain(request) : answer;   // why: a store that closes under the wait is the stop, not the run
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            return CallAgain(request);
        }
    }

    private static WaitForWorkflowRunResponse CallAgain(WaitForWorkflowRunRequest request) =>
        WaitForWorkflowRunResponse.CallAgain(request.Run, WaitForWorkflowRunResponse.Stopping, waitedSeconds: 0);
}
