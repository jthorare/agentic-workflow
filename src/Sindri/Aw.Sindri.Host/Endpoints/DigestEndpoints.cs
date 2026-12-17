using Aw.Kernel.Services;
using Aw.Sindri.Features.GetDigest;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/digest (issue 5255): the newest daily digest and the next due time. A session reads its own repo's lines and the count of the rest.</summary>
internal static class DigestEndpoints
{
    internal static RouteGroupBuilder MapGetDigest(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/digest", static async (IService<GetDigestRequest, GetDigestResponse> service, CancellationToken ct) =>
            (await service.Handle(new GetDigestRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
