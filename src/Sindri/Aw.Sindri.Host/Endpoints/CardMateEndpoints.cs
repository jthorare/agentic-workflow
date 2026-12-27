using Aw.Kernel.Services;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The card's Mate (W9): POST /sindri/board-cards/answer passes on an answer of the owner. It is a contract for now and refuses with SND-BOARD-012.</summary>
internal static class CardMateEndpoints
{
    internal static RouteGroupBuilder MapCardMateWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/board-cards/answer", static async (AnswerForOwnerRequest request, IService<AnswerForOwnerRequest, AnswerForOwnerResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
