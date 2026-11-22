using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Features.MarkAllRead;
using Aw.Sindri.Features.MoveReadPointer;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Messages local writes under /sindri/messages (messages spec §8.2; commands, M1h): one conversation's read pointer ('e' in Unread, 'u') and Mark all
/// read with its Undo. Each binds its body and calls one service; they write messages.db only, never the ledger or Slack. The owner's: a session is refused
/// by the catalog row (SND-AUTH-002).
/// </summary>
internal static class MessagesWriteEndpoints
{
    internal static RouteGroupBuilder MapMessagesWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/messages/conversations/{id}/read", static async (string id, ReadPointerBody body, IService<MoveReadPointerRequest, MoveReadPointerResponse> service, CancellationToken ct) =>
            await Move(body.ToRequest(id, ReadPointerMove.Read), service, ct).ConfigureAwait(false));
        _ = group.MapPost("/messages/conversations/{id}/unread", static async (string id, ReadPointerBody body, IService<MoveReadPointerRequest, MoveReadPointerResponse> service, CancellationToken ct) =>
            await Move(body.ToRequest(id, ReadPointerMove.Unread), service, ct).ConfigureAwait(false));
        _ = group.MapPost("/messages/lists/unread/read", static async (MarkAllReadBody body, IService<MarkAllReadRequest, MarkAllReadResponse> service, CancellationToken ct) =>
            await MarkAll(body.ToRequest(undo: false), service, ct).ConfigureAwait(false));
        _ = group.MapPost("/messages/lists/unread/unread", static async (MarkAllReadBody body, IService<MarkAllReadRequest, MarkAllReadResponse> service, CancellationToken ct) =>
            await MarkAll(body.ToRequest(undo: true), service, ct).ConfigureAwait(false));
        return group;
    }

    private static async Task<IResult> Move(Result<MoveReadPointerRequest> request, IService<MoveReadPointerRequest, MoveReadPointerResponse> service, CancellationToken ct) =>
        request.IsError ? request.ToHttpResult() : (await service.Handle(request.Value, ct).ConfigureAwait(false)).ToHttpResult();

    private static async Task<IResult> MarkAll(Result<MarkAllReadRequest> request, IService<MarkAllReadRequest, MarkAllReadResponse> service, CancellationToken ct) =>
        request.IsError ? request.ToHttpResult() : (await service.Handle(request.Value, ct).ConfigureAwait(false)).ToHttpResult();
}
