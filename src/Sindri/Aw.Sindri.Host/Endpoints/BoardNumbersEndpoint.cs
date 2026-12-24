using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Boards;
using Microsoft.AspNetCore.Mvc;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/boards/{board}/numbers?since=&amp;public=1: a board's numbers for a period ('sindri board numbers'); 'public' leaves every name out.</summary>
internal static class BoardNumbersEndpoint
{
    internal static RouteGroupBuilder MapBoardNumbers(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/boards/{board}/numbers", static async Task<IResult> (string board, string? since, [FromQuery(Name = "public")] string? numbersOnly, string? fence, IService<GetBoardNumbersRequest, GetBoardNumbersResponse> service, ICallerContextAccessor callers, IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetBoardNumbersRequest(board, since ?? "7d", string.Equals(numbersOnly, "1", StringComparison.Ordinal)), ct).ConfigureAwait(false);
            return !read.IsError && BoardEndpoints.Fenced(callers, fence) ? fencing.Numbers(read.Value) : read.ToHttpResult();
        });
        return group;
    }
}
