using Aw.Kernel.Services;
using Aw.Sindri.Features.InboxTriage;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/triage/{key}/reopen ('sindri triage reopen'): puts a held question back for triage and queues a new triage attempt; a person or an agent session may call it.</summary>
internal static class ReopenTriageEndpoint
{
    internal static RouteGroupBuilder MapReopenTriage(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/triage/{key}/reopen", static async (string key, IService<ReopenTriageRequest, ReopenTriageResponse> service, CancellationToken ct) =>
            (await service.Handle(new ReopenTriageRequest(key), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Home.Http.ReopenTriageResponse>();
        return group;
    }
}
