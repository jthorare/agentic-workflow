using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The merge permission and the one merge step (seam B): POST /sindri/boards/{board}/merge-permission, /board-cards/merge-permission (both the owner's only) and /board-cards/merge.
/// The two permission routes are a contract for now and refuse with SND-BOARD-012; /board-cards/merge merges a card's pull request, for the owner's own call only.
/// </summary>
internal static class MergeEndpoints
{
    internal static RouteGroupBuilder MapMergeWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/boards/{board}/merge-permission", static async (string board, BoardMergePermissionBody body, IService<SetBoardMergePermissionRequest, SetBoardMergePermissionResponse> service, CancellationToken ct)
            => (await service.Handle(new SetBoardMergePermissionRequest(board, body.Permission), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/board-cards/merge-permission", static async (SetCardMergePermissionRequest request, IService<SetCardMergePermissionRequest, SetCardMergePermissionResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/board-cards/merge", static async (MergeCardRequest request, IService<MergeCardRequest, MergeCardResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.CardMergeBody, Contracts.Boards.CardMergeResult>();
        return group;
    }

    internal sealed record BoardMergePermissionBody(BoardMergeRule Permission);
}
