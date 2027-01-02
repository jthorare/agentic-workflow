using Aw.Kernel.Services;
using Aw.Sindri.Features.ContextCalls;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/index/purge: what one record source holds, and with confirm its deletion. A person at this computer or an agent session may (a desk row), not a paired device or a service; the CLI asks for a typed yes at a terminal before it confirms.</summary>
internal static class PurgeIndexSourceEndpoint
{
    internal static RouteGroupBuilder MapPurgeIndexSource(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/index/purge", static async (PurgeIndexSourceRequest request, IService<PurgeIndexSourceRequest, IndexPurgeView> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Context.Http.PurgeIndexSourceRequest, Contracts.Context.Http.IndexPurgeView>();
        return group;
    }
}
