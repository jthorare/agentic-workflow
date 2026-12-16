using Aw.Kernel.Services;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The board reads (boards spec D14): GET /sindri/boards (the list) and GET /sindri/boards/{board} (one board with its cards and the open-PR radar). Each binds, calls one service and maps the result.</summary>
internal static class BoardEndpoints
{
    internal static RouteGroupBuilder MapBoardReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/boards", static async Task<IResult> (IService<GetBoardsRequest, GetBoardsResponse> service, CancellationToken ct)
            => (await service.Handle(new GetBoardsRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapGet("/boards/{board}", static async Task<IResult> (string board, IService<GetBoardsRequest, GetBoardsResponse> service, CancellationToken ct)
            => (await service.Handle(new GetBoardsRequest(board), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
