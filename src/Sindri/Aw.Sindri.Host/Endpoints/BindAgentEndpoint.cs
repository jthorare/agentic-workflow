using Aw.Kernel.Services;
using Aw.Sindri.Features.BindAgent;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/agents/bind (boards spec D6; command, a session may call it): body {"issue", "pr", "card", "rexBlock"}, at least one of the first three. It binds the calling session and no other: the body has no session field. 200 is the session and its links; SND-AUTH-002 when the caller's own session can't be found.</summary>
internal static class BindAgentEndpoint
{
    internal static RouteGroupBuilder MapBindAgent(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/agents/bind", static async (BindAgentRequest body, IService<BindAgentRequest, BindAgentResponse> service, CancellationToken ct) =>
            (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Sessions.Http.BindAgentRequest, Contracts.Sessions.Http.BindAgentResponse>();
        return group;
    }
}
