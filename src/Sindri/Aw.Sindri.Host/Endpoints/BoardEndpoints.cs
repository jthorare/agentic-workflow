using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The board reads (boards spec D14): GET /sindri/boards (the list and the session links) and GET /sindri/boards/{board} (one board with its cards and the open-PR radar). Each binds, calls one service and maps the result.
/// A session caller's answer, and any caller's that sends fence=1, has the names, PR titles and authors inside the untrusted fence.
/// </summary>
internal static class BoardEndpoints
{
    internal static RouteGroupBuilder MapBoardReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/boards", static async Task<IResult> (string? fence, IService<GetBoardsRequest, GetBoardsResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct)
            => Answer(await service.Handle(new GetBoardsRequest(), ct).ConfigureAwait(false), callers, fence, fencing));
        _ = group.MapGet("/boards/{board}", static async Task<IResult> (string board, string? fence, IService<GetBoardsRequest, GetBoardsResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct)
            => Answer(await service.Handle(new GetBoardsRequest(board), ct).ConfigureAwait(false), callers, fence, fencing));
        return group;
    }

    private static IResult Answer(Aw.Kernel.Result<GetBoardsResponse> read, ICallerContextAccessor callers, string? fence, IBoardFencing fencing) =>
        read.IsError || !(callers.Current?.Class == CallerClass.Session || TodoWire.Piped(fence)) ? read.ToHttpResult() : fencing.Boards(read.Value);
}
