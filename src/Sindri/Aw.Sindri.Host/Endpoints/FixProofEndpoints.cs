using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Boards.FixProofs;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The proof of a repair (issue 7049): GET /sindri/board-cards/{card}/proof and /proof/old or /proof/new (a picture) read; POST /sindri/board-cards/proof-check hands in a check and
/// POST /sindri/board-cards/prove runs it as a job. No route takes a verdict.
/// POST /sindri/board-cards/proof-policy says what the proof has to show, and POST /sindri/board-cards/{card}/proof/accept-baseline accepts new pictures.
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
        _ = group.MapGet("/board-cards/{card}/proof/{side}",
            static async (string card, string side, string? key, IService<GetProofPictureRequest, GetProofPictureResponse> service, CancellationToken ct)
            => (await service.Handle(new GetProofPictureRequest(card, side, key), ct).ConfigureAwait(false)).ToHttpResult())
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
        _ = group.MapPost("/board-cards/proof-policy", static async (
            SetCardProofPolicyRequest body, IService<SetCardProofPolicyRequest, SetCardProofPolicyResponse> service, CancellationToken ct)
            => (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.Http.SetCardProofPolicyRequest, Contracts.Boards.Http.SetCardProofPolicyResponse>();
        _ = group.MapPost("/board-cards/{card}/proof/accept-baseline", static async (
            string card, AcceptProofBaselineBody body, IService<AcceptProofBaselineRequest, AcceptProofBaselineResponse> service, CancellationToken ct)
            => (await service.Handle(new AcceptProofBaselineRequest(card, body.Head, body.BaselineKey, body.AcceptAll),
                ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.Http.AcceptProofBaselineBody, Contracts.Boards.Http.AcceptProofBaselineResponse>();
        return group.MapJob<ProveFixRequest, ProveFixResult>("/board-cards/prove").MapJob<RunBoardProofRequest, ProveFixResult>("/board-cards/proof-run");
    }

    /// <summary>Which new pictures a person accepts.</summary>
    /// <param name="Head">The commit the person looked at.</param>
    /// <param name="BaselineKey">One screen.</param>
    /// <param name="AcceptAll">Or every screen that waits.</param>
    internal sealed record AcceptProofBaselineBody(string Head, string? BaselineKey = null, bool AcceptAll = false);
}
