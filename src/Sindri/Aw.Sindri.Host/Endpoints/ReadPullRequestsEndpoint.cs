using Aw.Kernel.Services;
using Aw.Sindri.Features.ReadPullRequests;

namespace Aw.Sindri.Host.Endpoints;

internal static class ReadPullRequestsEndpoint
{
    internal static RouteGroupBuilder MapReadPullRequests(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/reviews/repos", static async (ReadPullRequestsRequest request, IService<ReadPullRequestsRequest, ReadPullRequestsResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Reviews.ReadPullsSend, Contracts.Reviews.ReadPullsSaved>();
        return group;
    }
}
