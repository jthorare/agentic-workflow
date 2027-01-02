using Aw.Kernel.Services;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.ListUsageLimits;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/usage-limits: how much of each provider is left, as percentages and times. GET /sindri/agent-choices: the agents a person can pick, with their models.</summary>
internal static class UsageEndpoints
{
    internal static RouteGroupBuilder MapUsageReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/usage-limits", static async (IService<ListUsageLimitsRequest, ListUsageLimitsResponse> service, CancellationToken ct) =>
            (await service.Handle(new ListUsageLimitsRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.UsageLimitsView>();
        _ = group.MapGet("/agent-choices", static async (IService<ListAgentChoicesRequest, ListAgentChoicesResponse> service, CancellationToken ct) =>
            (await service.Handle(new ListAgentChoicesRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.AgentChoicesView>();
        return group;
    }
}
