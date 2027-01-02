using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Sessions;

namespace Aw.Sindri.Ui.Api;

internal partial interface ISindriApi
{
    /// <summary>GET /sindri/sessions/{provider}/{id}/messages: what the owner and one agent said. Reads only.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="session">The session.</param>
    /// <param name="after">The place of the last message the caller has, or null for the newest ones.</param>
    /// <param name="conversation">The conversation that place belongs to.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The messages, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<SessionMessagesView>> GetSessionMessages(Uri api, SessionKey session, long? after, string? conversation, CancellationToken cancellationToken);

    /// <summary>GET /sindri/sessions/{provider}/{id}/messages?before=: the messages before a place. Reads only.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="session">The session.</param>
    /// <param name="before">A place from an earlier answer.</param>
    /// <param name="conversation">The conversation that place belongs to.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The messages, the API's refusal (SND-CHAT-002, 006), or SND-UI-002/003.</returns>
    public Task<Result<SessionMessagesView>> GetOlderSessionMessages(Uri api, SessionKey session, long before, string conversation, CancellationToken cancellationToken);

    /// <summary>POST /sindri/sessions/{provider}/{id}/messages: types one message into the session's terminal, once per id.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="session">The session.</param>
    /// <param name="body">The message.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What became of it, the API's refusal (SND-CHAT-001 to 009: nothing was typed; 008 a draft stands in the agent's box, 009 its prompt reads vim keys), or SND-UI-002/003.</returns>
    public Task<Result<MateMessageResult>> MessageSession(Uri api, SessionKey session, MateMessageBody body, CancellationToken cancellationToken);
}
