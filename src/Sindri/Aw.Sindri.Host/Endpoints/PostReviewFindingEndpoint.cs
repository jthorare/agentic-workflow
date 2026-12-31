using Aw.Kernel.Services;
using Aw.Sindri.Features.PostReviewFinding;

namespace Aw.Sindri.Host.Endpoints;

internal static class PostReviewFindingEndpoint
{
    internal static RouteGroupBuilder MapPostReviewFinding(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/reviews/{owner}/{repo}/{number:int}/comment", static async (string owner, string repo, int number, ReviewFindingBody body, IService<PostReviewFindingRequest, PostReviewFindingResponse> service, CancellationToken ct)
            => (await service.Handle(body.ToRequest(owner, repo, number), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Reviews.ReviewFindingSend, Contracts.Reviews.ReviewFindingPosted>();
        return group;
    }
}
