using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Sessions;

namespace Aw.Sindri.Ui.Testing;

internal sealed partial class FakeSindriApi
{
    /// <summary>What both reads of a session's chat answer: no chat until a test sets one.</summary>
    public Result<SessionMessagesView> SessionMessages { get; set; } = new SessionMessagesView(Conversation: null, "unknown", []);

    public Task<Result<SessionMessagesView>> GetSessionMessages(Uri api, SessionKey session, long? after, string? conversation, CancellationToken cancellationToken) =>
        Held("session messages", SessionMessages);

    public Task<Result<SessionMessagesView>> GetOlderSessionMessages(Uri api, SessionKey session, long before, string conversation, CancellationToken cancellationToken) =>
        Held("session older", SessionMessages);

    public Task<Result<MateMessageResult>> MessageSession(Uri api, SessionKey session, MateMessageBody body, CancellationToken cancellationToken) =>
        Held("session say", (Result<MateMessageResult>)new MateMessageResult(body.Id, "delivered"));
}
