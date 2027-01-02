using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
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
            // why: a caller that asked for the numbers alone must never get names because it spelled it 'true'
            if (numbersOnly is not (null or "0" or "1"))
            {
                return ((Result<GetBoardNumbersResponse>)SindriErrors.InvalidInput.With("public is 0 or 1")).ToHttpResult();
            }

            var read = await service.Handle(new GetBoardNumbersRequest(board, since ?? "7d", string.Equals(numbersOnly, "1", StringComparison.Ordinal)), ct).ConfigureAwait(false);
            return !read.IsError && BoardEndpoints.Fenced(callers, fence) ? fencing.Numbers(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Boards.Http.GetBoardNumbersResponse>();
        return group;
    }
}
