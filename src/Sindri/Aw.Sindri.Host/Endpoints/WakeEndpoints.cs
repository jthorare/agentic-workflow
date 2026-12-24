using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Features.WakeCardAgent;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/agents/wake, POST /sindri/agents/wake/cancel and GET /sindri/boards/cards/{card}/agent (issue 6030; docs/teams/linux/seams.md sections 1 and 2).</summary>
internal static class WakeEndpoints
{
    internal static RouteGroupBuilder MapWakeRead(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/boards/cards/{card}/agent", static async (string card, IService<GetCardAgentRequest, CardAgentSeat> service, CancellationToken ct)
            => (await service.Handle(new GetCardAgentRequest(card), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    internal static RouteGroupBuilder MapWakeWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/agents/wake", static async (WakeCardAgentRequest request, IService<WakeCardAgentRequest, WakeCardAgentResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/agents/wake/cancel", static async (CancelCardWakeRequest request, IService<CancelCardWakeRequest, CancelCardWakeResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
