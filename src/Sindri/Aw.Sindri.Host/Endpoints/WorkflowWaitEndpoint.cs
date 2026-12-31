using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.GetWorkflowRun;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/workflow-runs/{run}/wait[?timeoutSeconds=&amp;after=] (issue 6379; query): answers when the run asks something or ends. A session caller gets the run's text fenced. Not open to a paired device, like the run read.</summary>
internal static class WorkflowWaitEndpoint
{
    internal static RouteGroupBuilder MapWorkflowWait(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/workflow-runs/{run}/wait", static async Task<IResult> (string run, int? timeoutSeconds, long? after, IService<WaitForWorkflowRunRequest, WaitForWorkflowRunResponse> service,
                ICallerContextAccessor callers, IWorkflowWaitFencing fencing, IHostApplicationLifetime lifetime, HttpContext context) =>
        {
            var parsed = WorkflowReadEndpoints.Run(run);
            if (parsed.IsError)
            {
                return ((Result<WaitForWorkflowRunResponse>)parsed.Error).ToHttpResult();
            }

            context.Response.Headers.CacheControl = "no-store";
            var request = new WaitForWorkflowRunRequest(parsed.Value, timeoutSeconds, after);
            var answer = await WorkflowWaits.UntilStop(token => service.Handle(request, token), lifetime, parsed.Value, context.RequestAborted).ConfigureAwait(false);
            return answer.IsError || callers.Current?.Class != CallerClass.Session ? answer.ToHttpResult() : fencing.Answer(answer.Value);
        })
            .WithContract<Contracts.Workflows.Http.WaitForWorkflowRunResponse>();
        return group;
    }
}
