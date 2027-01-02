using Aw.Kernel.Services;
using Aw.Sindri.Features.ExtraUsage;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/quota/extra-usage and POST /sindri/quota/extra-usage-decision (issue 5696): the agents at the daily cap, and the owner's answer.</summary>
internal static class ExtraUsageEndpoints
{
    internal static RouteGroupBuilder MapExtraUsageRead(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/quota/extra-usage", static async (IService<ListExtraUsageRequest, ExtraUsageList> service, CancellationToken ct)
            => (await service.Handle(new ListExtraUsageRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Quota.ExtraUsageListView>();
        return group;
    }

    internal static RouteGroupBuilder MapExtraUsageWrite(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/quota/extra-usage-decision", static async (DecideExtraUsageRequest request,
            IService<DecideExtraUsageRequest, ExtraUsageRow> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Quota.ExtraUsageDecisionBody, Contracts.Quota.ExtraUsageView>();
        return group;
    }
}
