using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.ArmWorkflowTimer;
using ArmWorkflowTimerBody = Aw.Sindri.Contracts.Workflows.Http.ArmWorkflowTimerBody;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/workflow-runs/{run}/timers ('sindri wf timer'): wakes an agent node's session later.</summary>
internal static class ArmWorkflowTimerEndpoint
{
    internal static RouteGroupBuilder MapArmWorkflowTimer(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/workflow-runs/{run}/timers", static async (string run, ArmWorkflowTimerBody? body, IService<ArmWorkflowTimerRequest, ArmWorkflowTimerResponse> service, ICallerContextAccessor callers, CancellationToken ct) =>
        {
            if (!WorkflowRunId.TryFrom(run, out var parsed))
            {
                return ((Result<ArmWorkflowTimerResponse>)SindriErrors.InvalidInput.With($"'{run}' is not a run id ('<slug>@<revision>:<occurrence>')")).ToHttpResult();
            }

            return (await service.Handle(Request(parsed, body, callers.Current), ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Workflows.Http.ArmWorkflowTimerResponse>();
        return group;
    }

    private static ArmWorkflowTimerRequest Request(WorkflowRunId run, ArmWorkflowTimerBody? body, CallerContext? caller)
    {
        body ??= new ArmWorkflowTimerBody(Note: null, Key: null);
        return new(run, body.Node, body.Item, body.Delay, body.At, body.Note ?? string.Empty, body.Key ?? string.Empty, caller?.Actor ?? "owner", caller?.Launch);
    }
}
