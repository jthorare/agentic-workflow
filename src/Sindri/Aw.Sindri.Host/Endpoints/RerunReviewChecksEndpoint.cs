using Aw.Kernel.Services;
using Aw.Sindri.Features.RerunReviewChecks;

namespace Aw.Sindri.Host.Endpoints;

internal static class RerunReviewChecksEndpoint
{
    internal static RouteGroupBuilder MapRerunReviewChecks(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/reviews/{owner}/{repo}/{number:int}/rerun-checks", static async (string owner, string repo, int number, ReviewRerunBody body, IService<RerunReviewChecksRequest, RerunReviewChecksResponse> service, CancellationToken ct)
            => (await service.Handle(new RerunReviewChecksRequest(owner, repo, number, body.Head), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
