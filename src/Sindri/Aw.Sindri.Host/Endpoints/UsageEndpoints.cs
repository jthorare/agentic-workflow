using Aw.Kernel.Services;
using Aw.Sindri.Features.ListUsageLimits;
using Aw.Sindri.Host.Wire;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/usage-limits: how much of each provider is left, as percentages and times.</summary>
internal static class UsageEndpoints
{
    internal static RouteGroupBuilder MapUsageReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/usage-limits", static async (IService<ListUsageLimitsRequest, ListUsageLimitsResponse> service, CancellationToken ct) =>
            (await service.Handle(new ListUsageLimitsRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
