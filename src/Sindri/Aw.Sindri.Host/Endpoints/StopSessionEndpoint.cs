using Aw.Kernel.Services;
using Aw.Sindri.Features.StopSession;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// POST /sindri/sessions/{provider}/{id}/stop (issue 7150; command) ends one agent, and GET /sindri/sessions/{provider}/{id}/commands (query) names what would end with it.
/// Both are the owner's only: an agent session, the Mate too, and a paired device are refused.
/// </summary>
internal static class StopSessionEndpoint
{
    internal static RouteGroupBuilder MapStopSession(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/sessions/{provider}/{id}/stop", static async (string provider, string id, IService<StopSessionRequest, StopSessionResponse> service, CancellationToken ct) =>
        {
            var session = SessionRoute.Ref(provider, id);
            return session.IsError
                ? session.ToHttpResult()
                : (await service.Handle(new StopSessionRequest(session.Value), ct).ConfigureAwait(false)).ToHttpResult();
        });
        return group;
    }

    internal static RouteGroupBuilder MapSessionCommands(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/sessions/{provider}/{id}/commands", static async (string provider, string id, IService<GetSessionCommandsRequest, GetSessionCommandsResponse> service, CancellationToken ct) =>
        {
            var session = SessionRoute.Ref(provider, id);
            return session.IsError
                ? session.ToHttpResult()
                : (await service.Handle(new GetSessionCommandsRequest(session.Value), ct).ConfigureAwait(false)).ToHttpResult();
        });
        return group;
    }
}
