using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The board routes (boards spec D14): GET /sindri/boards (the list and the session links), GET /sindri/boards/{board} (one board with its cards and the open-PR radar) and
/// GET /sindri/board-cards/{card} (one card with its links and history, issue 5247). Each binds, calls one service and maps the result.
/// A session caller's answer, and any caller's that sends fence=1, has the names, PR titles and authors inside the untrusted fence.
/// </summary>
internal static class BoardEndpoints
{
    internal static RouteGroupBuilder MapBoardReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/boards", static async Task<IResult> (string? fence, IService<GetBoardsRequest, GetBoardsResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetBoardsRequest(), ct).ConfigureAwait(false);
            return !read.IsError && Fenced(callers, fence) ? fencing.Boards(read.Value) : read.ToHttpResult();
        });
        _ = group.MapGet("/boards/{board}", static async Task<IResult> (string board, string? fence, IService<GetBoardsRequest, GetBoardsResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetBoardsRequest(board), ct).ConfigureAwait(false);
            return !read.IsError && Fenced(callers, fence) ? fencing.Boards(read.Value) : read.ToHttpResult();
        });
        _ = group.MapGet("/board-cards/{card}", static async Task<IResult> (string card, string? fence, IService<GetBoardCardRequest, GetBoardCardResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetBoardCardRequest(card), ct).ConfigureAwait(false);
            return !read.IsError && Fenced(callers, fence) ? fencing.Card(read.Value) : read.ToHttpResult();
        });
        return group;
    }

    /// <summary>POST /sindri/boards (issue 5044): makes a board. POST /sindri/boards/{board}/wall (boards spec PR 12): syncs live panes to Rex wall. POST /sindri/board-cards, /board-cards/link and /board-cards/reopen (issue 5247), /board-cards/hands-off and /board-cards/move (boards spec REQ-9): the owner's card writes. Each binds, calls one service and maps the result.</summary>
    internal static RouteGroupBuilder MapBoardWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/boards", static async (CreateBoardRequest request, IService<CreateBoardRequest, CreateBoardResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/boards/{board}/wall", static async (string board, SyncRexWallBody? body, IService<SyncRexWallRequest, SyncRexWallResponse> service, CancellationToken ct)
            => (await service.Handle(new SyncRexWallRequest(board, body?.Rebuild ?? false), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/board-cards", static async (UpsertBoardCardRequest request, IService<UpsertBoardCardRequest, BoardCardResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/board-cards/link", static async (LinkBoardCardRequest request, IService<LinkBoardCardRequest, BoardCardResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/board-cards/reopen", static async (ReopenBoardCardRequest request, IService<ReopenBoardCardRequest, BoardCardResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/board-cards/hands-off", static async (SetBoardCardHandsOffRequest request, IService<SetBoardCardHandsOffRequest, BoardCardHandsOffResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/board-cards/move", static async (MoveBoardCardRequest request, IService<MoveBoardCardRequest, BoardCardResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    internal sealed record SyncRexWallBody(bool Rebuild = false);

    // Called from the route lambdas, with ToHttpResult, so Endpoints never names the host namespace's HttpResults from a method of its own (ARCH-CYCLE-001).
    private static bool Fenced(ICallerContextAccessor callers, string? fence) => callers.Current?.Class == CallerClass.Session || TodoWire.Piped(fence);
}
