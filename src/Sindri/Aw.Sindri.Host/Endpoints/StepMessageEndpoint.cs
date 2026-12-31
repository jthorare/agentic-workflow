using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.GetStepMessage;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/workflow-runs/{run}/last-message[?node=&amp;item=] (issue 6762; query): what an agent step said last, of the step named or of the one that ended last. A session reads the steps of its own repo only. An agent, the Mate too, gets the text fenced. Not open to a paired device, like the run read.</summary>
internal static class StepMessageEndpoint
{
    internal static RouteGroupBuilder MapStepMessage(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/workflow-runs/{run}/last-message", static async (string run, string? node, int? item, IService<GetStepMessageRequest, GetStepMessageResponse> service,
                ICallerContextAccessor callers, IRunFencing fencing, CancellationToken ct) =>
        {
            var asked = Ask(run, node, item);
            if (asked.IsError)
            {
                return ((Result<GetStepMessageResponse>)asked.Error).ToHttpResult();
            }

            var answer = await service.Handle(asked.Value, ct).ConfigureAwait(false);
            return answer.IsSuccess && callers.Current is { Class: CallerClass.Session } or { IsMate: true } ? fencing.Message(answer.Value) : answer.ToHttpResult();
        })
            .WithContract<Contracts.Workflows.StepMessageView>();
        return group;
    }

    private static Result<GetStepMessageRequest> Ask(string run, string? node, int? item)
    {
        var parsed = WorkflowReadEndpoints.Run(run);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        if (node is null)
        {
            return new GetStepMessageRequest(parsed.Value);
        }

        return NodeId.TryFrom(node, out var step)
            ? new GetStepMessageRequest(parsed.Value, step, item ?? 0)
            : SindriErrors.InvalidInput.With($"'{node}' is not a step id");
    }
}
