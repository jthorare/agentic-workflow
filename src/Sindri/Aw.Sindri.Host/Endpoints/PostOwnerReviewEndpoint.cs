using Aw.Kernel.Services;
using Aw.Sindri.Features.PostOwnerReview;

namespace Aw.Sindri.Host.Endpoints;

internal static class PostOwnerReviewEndpoint
{
    internal static RouteGroupBuilder MapPostOwnerReview(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/reviews/{owner}/{repo}/{number:int}/post", static async (string owner, string repo, int number, OwnerReviewBody body, IService<PostOwnerReviewRequest, PostOwnerReviewResponse> service, CancellationToken ct)
            => (await service.Handle(body.ToRequest(owner, repo, number), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
