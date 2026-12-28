using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Api;

internal partial interface ISindriApi
{
    /// <summary>GET /sindri/mate/messages: what the owner and the Mate said. Reads only.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="after">The place of the last message the caller has, or null for the newest ones.</param>
    /// <param name="conversation">The conversation that place belongs to.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The messages, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<MateMessagesView>> GetMateMessages(Uri api, long? after, string? conversation, CancellationToken cancellationToken);

    /// <summary>GET /sindri/mate/messages?before=: the messages before a place. An older Sindri answers the newest ones. Reads only.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="before">A place from an earlier answer.</param>
    /// <param name="conversation">The conversation that place belongs to.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The messages, the API's refusal (SND-MATE-009, 010, 014), or SND-UI-002/003.</returns>
    public Task<Result<MateMessagesView>> GetOlderMateMessages(Uri api, long before, string conversation, CancellationToken cancellationToken);

    /// <summary>POST /sindri/mate/messages: types one message into the Mate's terminal, once per id.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The message.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What became of it, the API's refusal (SND-MATE-009 to 013: nothing was typed), or SND-UI-002/003.</returns>
    public Task<Result<MateMessageResult>> MessageMate(Uri api, MateMessageBody body, CancellationToken cancellationToken);
}
