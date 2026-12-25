using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Host.Commands;

/// <summary>What 'board card reply' adds to an error about sending the same text again.</summary>
internal static class BoardCardReplyAdvice
{
    private const string LeaveOut = "to send it again, leave out --reply-id";

    // why: SND-WAKE-005 says what to do itself, and a wake under that id may hold this very text; "reply_conflict:" holds another reply.
    internal static string For(Error error, string id) =>
        !BoardReplyId.TryFrom(id, out _) || error.Code == SindriErrors.WakeRequestIdReused.Code || error.Message.StartsWith("reply_conflict:", StringComparison.Ordinal) ? string.Empty
        : error.Code == SindriErrors.ReplyNeedsNewId.Code ? Spent(error.Message)
        : Unanswered(error) ? $" (to try again without sending it twice, add --reply-id {id})"
        : $" (to try again without sending it twice, add --reply-id {id}; if Sindri then says the id is spent, leave it out)";

    // why: a released reply may have arrived. Only the sentence of a refused one says it never did, so any other wording gets the look.
    private static string Spent(string message) =>
        message.Contains("this reply was refused", StringComparison.Ordinal) ? $" ({LeaveOut})" : $" (look at the agent's terminal first; {LeaveOut})";

    // a lost request, a 5xx or a body without a code
    private static bool Unanswered(Error error) => error.Kind is ErrorKind.Unavailable or ErrorKind.Timeout || error.Code == SindriErrors.ApiNoCode.Code;
}
