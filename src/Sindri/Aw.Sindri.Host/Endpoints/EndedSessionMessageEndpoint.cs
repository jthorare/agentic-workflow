using Aw.Kernel.Services;
using Aw.Sindri.Features.GetEndedSessionMessage;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/sessions/{provider}/{id}/last-message (issue 7009; query): what a recently ended session said last. The owner's only, so nothing is fenced: an agent, the Mate too, is refused. Not open to a paired device.</summary>
internal static class EndedSessionMessageEndpoint
{
    internal static RouteGroupBuilder MapEndedSessionMessage(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/sessions/{provider}/{id}/last-message", static async (string provider, string id, IService<GetEndedSessionMessageRequest, GetEndedSessionMessageResponse> service, CancellationToken ct) =>
        {
            var session = SessionRoute.Ref(provider, id);
            return session.IsError
                ? session.ToHttpResult()
                : (await service.Handle(new GetEndedSessionMessageRequest(session.Value), ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Workflows.StepMessageView>();
        return group;
    }
}
