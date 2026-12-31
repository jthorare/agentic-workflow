using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Testing;

internal sealed partial class FakeSindriApi
{
    /// <summary>What GetMateMessages answers: no chat until a test sets one.</summary>
    public Result<MateMessagesView> MateMessages { get; set; } = new MateMessagesView(Conversation: null, "unknown", []);

    /// <summary>What GetOlderMateMessages answers: nothing older until a test sets it.</summary>
    public Result<MateMessagesView> OlderMateMessages { get; set; } = new MateMessagesView(Conversation: null, "unknown", []);

    /// <summary>What MessageMate answers.</summary>
    public Func<MateMessageBody, Result<MateMessageResult>> MateMessageAnswer { get; set; } = static body => new MateMessageResult(body.Id, "delivered");

    /// <summary>What ListMateAsks answers.</summary>
    public Result<MateAskView[]> MateAsks { get; set; } = Array.Empty<MateAskView>();

    /// <summary>What GetMateAsk answers by id.</summary>
    public Func<string, Result<MateAskView>> MateAskAnswer { get; set; } = static id =>
        new Error("SND-MATE-015", ErrorKind.NotFound, $"No question {id}");

    /// <summary>What AnswerMateAsk answers.</summary>
    public Func<string, AnswerMateAskBody, Result<MateAskView>> AnswerMateAskHandler { get; set; } = static (id, body) =>
        new MateAskView(id, "crd_fake", "answered", "Question?", "session:agent", A.Noon, "delivered", body.Answer, "human:http");

    /// <summary>What GetStandingInstructions answers.</summary>
    public Func<string?, Result<StandingInstructionsView>> StandingInstructionsAnswer { get; set; } = static _ =>
        new StandingInstructionsView(string.Empty, string.Empty);

    /// <summary>What SetStandingInstructions answers.</summary>
    public Func<SetStandingInstructionsBody, Result<SetStandingInstructionsResult>> SetStandingInstructionsAnswer { get; set; } = static body =>
        new SetStandingInstructionsResult(body.Board, body.Text.Length);

    public Task<Result<MateMessagesView>> GetMateMessages(Uri api, long? after, string? conversation, CancellationToken cancellationToken) => Held("mate messages", MateMessages);

    public Task<Result<MateMessagesView>> GetOlderMateMessages(Uri api, long before, string conversation, CancellationToken cancellationToken) => Held("mate older", OlderMateMessages);

    public Task<Result<MateMessageResult>> MessageMate(Uri api, MateMessageBody body, CancellationToken cancellationToken) => Held("mate say", MateMessageAnswer(body));

    public Task<Result<MateAskView[]>> ListMateAsks(Uri api, CancellationToken cancellationToken) => Held("mate asks", MateAsks);

    public Task<Result<MateAskView>> GetMateAsk(Uri api, string id, CancellationToken cancellationToken) => Held("mate ask " + id, MateAskAnswer(id));

    public Task<Result<MateAskView>> AnswerMateAsk(Uri api, string id, AnswerMateAskBody body, CancellationToken cancellationToken) => Held("mate answer " + id, AnswerMateAskHandler(id, body));

    public Task<Result<StandingInstructionsView>> GetStandingInstructions(Uri api, string? board, CancellationToken cancellationToken) => Held("instructions get", StandingInstructionsAnswer(board));

    public Task<Result<SetStandingInstructionsResult>> SetStandingInstructions(Uri api, SetStandingInstructionsBody body, CancellationToken cancellationToken) => Held("instructions set", SetStandingInstructionsAnswer(body));
}
