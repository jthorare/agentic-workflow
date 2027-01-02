using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.WakeCardAgent;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/agents/wake, POST /sindri/agents/wake/cancel and GET /sindri/boards/cards/{card}/agent (issue 6030; docs/teams/linux/seams.md sections 1 and 2). The seat read fences the text of people and agents for a session caller and for fence=1.</summary>
internal static class WakeEndpoints
{
    internal static RouteGroupBuilder MapWakeRead(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/boards/cards/{card}/agent", static async Task<IResult> (string card, string? fence, IService<GetCardAgentRequest, CardAgentSeat> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetCardAgentRequest(card), ct).ConfigureAwait(false);
            return !read.IsError && BoardEndpoints.Fenced(callers, fence) ? fencing.Seat(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Boards.Http.CardAgentSeat>();
        return group;
    }

    internal static RouteGroupBuilder MapWakeWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/agents/wake", static async (WakeCardAgentRequest request, IService<WakeCardAgentRequest, WakeCardAgentResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.CardWakeBody, Contracts.Boards.CardWakeResult>();
        _ = group.MapPost("/agents/wake/cancel", static async (CancelCardWakeRequest request, IService<CancelCardWakeRequest, CancelCardWakeResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.CardWakeCancelBody, Contracts.Boards.CardWakeCancelResult>();
        return group;
    }
}
