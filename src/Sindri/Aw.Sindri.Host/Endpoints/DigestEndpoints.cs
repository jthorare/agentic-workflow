using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.GetDigest;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/digest (issue 5255): the newest daily digest and the next due time. A session reads its own repo's lines and the count of the rest, with titles and project names fenced.</summary>
internal static class DigestEndpoints
{
    internal static RouteGroupBuilder MapGetDigest(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/digest", static async Task<IResult> (string? fence, IService<GetDigestRequest, GetDigestResponse> service, ICallerContextAccessor callers, IHomeFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetDigestRequest(), ct).ConfigureAwait(false);
            return !read.IsError && TodoEndpoints.Fenced(callers, fence) ? fencing.Digest(read.Value) : read.ToHttpResult();
        })
            .WithContract<Contracts.Home.Http.GetDigestResponse>();
        return group;
    }
}
