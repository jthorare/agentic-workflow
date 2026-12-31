using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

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

    /// <summary>GET /sindri/mate/asks: lists open card-agent questions waiting on the Mate, newest first.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Open asks, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<MateAskView[]>> ListMateAsks(Uri api, CancellationToken cancellationToken);

    /// <summary>GET /sindri/mate/asks/{id}: reads one card-agent question to the Mate and its answer.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="id">The ask id (UUID v7).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The ask, the API's refusal (SND-MATE-015), or SND-UI-002/003.</returns>
    public Task<Result<MateAskView>> GetMateAsk(Uri api, string id, CancellationToken cancellationToken);

    /// <summary>POST /sindri/mate/asks/{id}/answer: records the owner's answer to a card-agent question.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="id">The ask id (UUID v7).</param>
    /// <param name="body">The answer text.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answered ask, the API's refusal (SND-MATE-015/016, SND-AUTH-002), or SND-UI-002/003.</returns>
    public Task<Result<MateAskView>> AnswerMateAsk(Uri api, string id, AnswerMateAskBody body, CancellationToken cancellationToken);

    /// <summary>GET /sindri/instructions[?board=]: reads the owner's standing instructions.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">Optional board id to also read that board's instructions.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The texts (and SHA-256 digests when reported), the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<StandingInstructionsView>> GetStandingInstructions(Uri api, string? board, CancellationToken cancellationToken);

    /// <summary>POST /sindri/instructions: updates the owner's standing instructions with optional expectedSha256 concurrency check.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The text, optional board id, and optional expectedSha256.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The stored character count, SND-INST-409 on conflict, SND-AUTH-002 on refusal, or SND-UI-002/003.</returns>
    public Task<Result<SetStandingInstructionsResult>> SetStandingInstructions(Uri api, SetStandingInstructionsBody body, CancellationToken cancellationToken);
}
