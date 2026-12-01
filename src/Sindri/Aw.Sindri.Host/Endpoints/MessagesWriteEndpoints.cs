using Aw.Kernel.Services;
using Aw.Sindri.Features.ConnectMessages;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Messages writes under /sindri/messages (messages spec §8.2; commands): POST /messages/connect, the owner's only (its catalog row has no SessionOk, so a
/// session gets SND-AUTH-002). The body carries the token from the CLI's no-echo prompt, or {"manifest": true}; it is never logged.
/// </summary>
internal static class MessagesWriteEndpoints
{
    internal static RouteGroupBuilder MapMessagesWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/messages/connect", static async (ConnectMessagesRequest request, IService<ConnectMessagesRequest, ConnectMessagesResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
