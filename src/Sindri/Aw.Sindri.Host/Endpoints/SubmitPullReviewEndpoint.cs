using Aw.Kernel.Services;
using Aw.Sindri.Features.SubmitPullReview;

namespace Aw.Sindri.Host.Endpoints;

internal static class SubmitPullReviewEndpoint
{
    internal static RouteGroupBuilder MapSubmitPullReview(this RouteGroupBuilder group)
    {
        _ = group.MapPost(
            "/reviews/{owner}/{repo}/{number:int}/submit",
            static async (
                string owner,
                string repo,
                int number,
                SubmitPullReviewBody body,
                IService<SubmitPullReviewRequest, SubmitPullReviewResponse> service,
                CancellationToken ct)
                => (await service.Handle(body.ToRequest(owner, repo, number), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Reviews.SubmitPullReviewSend, Contracts.Reviews.SubmitPullReviewResult>();
        return group;
    }
}
