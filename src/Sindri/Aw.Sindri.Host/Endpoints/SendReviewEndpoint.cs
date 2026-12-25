using Aw.Kernel.Services;
using Aw.Sindri.Features.SendReview;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/reviews/{owner}/{repo}/{number}/review: one GitHub review with its verdict, text and line comments (issue 3099).</summary>
internal static class SendReviewEndpoint
{
    internal static RouteGroupBuilder MapSendReview(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/reviews/{owner}/{repo}/{number:int}/review", static async (string owner, string repo, int number, ReviewSendBody body, IService<SendReviewRequest, SendReviewResponse> service, CancellationToken ct)
            => (await service.Handle(body.ToRequest(owner, repo, number), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
