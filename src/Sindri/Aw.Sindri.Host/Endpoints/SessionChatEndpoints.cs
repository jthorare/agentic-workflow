using Aw.Kernel.Services;
using Aw.Sindri.Features.SessionChat;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET and POST /sindri/sessions/{provider}/{id}/messages: the owner's chat with any agent session (issue 7040). Both services refuse every agent session.</summary>
internal static class SessionChatEndpoints
{
    internal static RouteGroupBuilder MapSessionChatRead(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/sessions/{provider}/{id}/messages", static async Task<IResult> (string provider, string id, long? after, string? conversation, long? before,
            IService<GetSessionMessagesRequest, GetSessionMessagesResponse> service, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var session = SessionRoute.Ref(provider, id);
            return session.IsError
                ? session.ToHttpResult()
                : (await service.Handle(new GetSessionMessagesRequest(session.Value, after, conversation, before), ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Sessions.SessionMessagesView>();
        return group;
    }

    internal static RouteGroupBuilder MapSessionChatWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/sessions/{provider}/{id}/messages", static async Task<IResult> (string provider, string id, MessageSessionBody body,
            IService<MessageSessionRequest, MessageSessionResponse> service, CancellationToken ct) =>
        {
            var session = SessionRoute.Ref(provider, id);
            return session.IsError
                ? session.ToHttpResult()
                : (await service.Handle(new MessageSessionRequest(session.Value, body.Id, body.Text, body.Conversation), ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Boards.MateMessageBody, Contracts.Boards.MateMessageResult>();
        return group;
    }

    internal sealed record MessageSessionBody(string Id, string Text, string Conversation);
}
