using Aw.Kernel.Services;
using Aw.Sindri.Core.FixProofs;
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
        _ = group.MapGet("/board-cards/{card}/proof", static async (string card, IService<GetFixProofRequest, GetFixProofResponse> service, CancellationToken ct)
            => (await service.Handle(new GetFixProofRequest(card), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapGet("/board-cards/{card}/proof/old", static async (string card, IService<GetProofPictureRequest, GetProofPictureResponse> service, CancellationToken ct)
            => (await service.Handle(new GetProofPictureRequest(card, ProofSide.Old), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapGet("/board-cards/{card}/proof/new", static async (string card, IService<GetProofPictureRequest, GetProofPictureResponse> service, CancellationToken ct)
            => (await service.Handle(new GetProofPictureRequest(card, ProofSide.New), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    internal static RouteGroupBuilder MapFixProofWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/board-cards/proof-check", static async (FreezeProofCheckRequest body, IService<FreezeProofCheckRequest, FreezeProofCheckResponse> service, CancellationToken ct)
            => (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult());
        return group.MapJob<ProveFixRequest, ProveFixResult>("/board-cards/prove");
    }
}
