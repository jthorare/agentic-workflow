using Aw.Kernel.Services;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.StopProcess;

namespace Aw.Sindri.Host.Endpoints;

internal static class StopProcessEndpoint
{
    internal static RouteGroupBuilder MapStopProcess(this RouteGroupBuilder group)
    {
        // '?agents=true' ends the agent sessions with the stop (sindri stop --agents); without it they go on (issue 6025)
        _ = group.MapPost("/stop", static async (bool? agents, IService<StopProcessRequest, StopProcessResponse> service, CancellationToken ct)
            => (await service.Handle(new StopProcessRequest(StopReason.Stop, agents ?? false), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.StopAcceptedView>();
        return group;
    }
}
