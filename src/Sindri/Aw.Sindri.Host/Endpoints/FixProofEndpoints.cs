using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Boards.FixProofs;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The proof of a repair (issue 7049): GET /sindri/board-cards/{card}/proof and /proof/old or /proof/new (a picture) read; POST /sindri/board-cards/proof-check hands in a check and
/// POST /sindri/board-cards/prove runs it as a job. No route takes a verdict.
/// </summary>
internal static class FixProofEndpoints
{
    internal static RouteGroupBuilder MapFixProofReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/board-cards/{card}/proof", static async Task<IResult> (string card,
            string? fence, IService<GetFixProofRequest, GetFixProofResponse> service, ICallerContextAccessor callers,
            IBoardFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetFixProofRequest(card), ct).ConfigureAwait(false);
            return read.IsSuccess && BoardEndpoints.Fenced(callers, fence) ? fencing.Proof(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Boards.CardProofView>();
        _ = group.MapGet("/board-cards/{card}/proof/{side}", static async (string card, string side, IService<GetProofPictureRequest, GetProofPictureResponse> service, CancellationToken ct)
            => (await service.Handle(new GetProofPictureRequest(card, side), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.ProofPictureView>();
        return group;
    }

    internal static RouteGroupBuilder MapFixProofWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/board-cards/proof-check", static async (FreezeProofCheckRequest body, IService<FreezeProofCheckRequest, FreezeProofCheckResponse> service, CancellationToken ct)
            => (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Home.Http.FreezeProofCheckRequest, Contracts.Home.Http.FreezeProofCheckResponse>();
        _ = group.MapPost("/board-cards/proof-ingest", static async (
            IngestProofPackRequest body, IService<IngestProofPackRequest, ProveFixResult> service, CancellationToken ct)
            => (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Home.Http.IngestProofPackRequest, Contracts.Home.Http.ProveFixResult>();
        return group.MapJob<ProveFixRequest, ProveFixResult>("/board-cards/prove").MapJob<RunBoardProofRequest, ProveFixResult>("/board-cards/proof-run");
    }
}
