using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Testing;

internal sealed partial class FakeSindriApi
{
    /// <summary>What GetMateMessages answers: no chat until a test sets one.</summary>
    public Result<MateMessagesView> MateMessages { get; set; } = new MateMessagesView(Conversation: null, "unknown", []);

    /// <summary>What MessageMate answers.</summary>
    public Func<MateMessageBody, Result<MateMessageResult>> MateMessageAnswer { get; set; } = static body => new MateMessageResult(body.Id, "delivered");

    public Task<Result<MateMessagesView>> GetMateMessages(Uri api, long? after, string? conversation, CancellationToken cancellationToken) => Held("mate messages", MateMessages);

    public Task<Result<MateMessageResult>> MessageMate(Uri api, MateMessageBody body, CancellationToken cancellationToken) => Held("mate say", MateMessageAnswer(body));
}
