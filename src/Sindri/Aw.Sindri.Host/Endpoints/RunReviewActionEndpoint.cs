using Aw.Kernel.Services;
using Aw.Sindri.Features.RunReviewAction;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/reviews/{owner}/{repo}/{number}/action: runs a custom shell action of the review bar (#5525 R3). For a person or an agent session.</summary>
internal static class RunReviewActionEndpoint
{
    internal static RouteGroupBuilder MapRunReviewAction(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/reviews/{owner}/{repo}/{number:int}/action", static async (string owner, string repo, int number, ReviewActionBody body, IService<RunReviewActionRequest, RunReviewActionResponse> service, CancellationToken ct)
            => (await service.Handle(body.ToRequest(owner, repo, number), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Reviews.ReviewActionSend, Contracts.Reviews.ReviewActionRan>();
        return group;
    }
}
