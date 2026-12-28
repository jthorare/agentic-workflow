using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Testing;

internal sealed partial class FakeSindriApi
{
    /// <summary>What both reads of a session's chat answer: no chat until a test sets one.</summary>
    public Result<SessionMessagesView> SessionMessages { get; set; } = new SessionMessagesView(Conversation: null, "unknown", []);

    public Task<Result<SessionMessagesView>> GetSessionMessages(Uri api, string provider, string id, long? after, string? conversation, CancellationToken cancellationToken) =>
        Held("session messages", SessionMessages);

    public Task<Result<SessionMessagesView>> GetOlderSessionMessages(Uri api, string provider, string id, long before, string conversation, CancellationToken cancellationToken) =>
        Held("session older", SessionMessages);

    public Task<Result<MateMessageResult>> MessageSession(Uri api, string provider, string id, MateMessageBody body, CancellationToken cancellationToken) =>
        Held("session say", (Result<MateMessageResult>)new MateMessageResult(body.Id, "delivered"));
}
