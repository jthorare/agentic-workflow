using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Commands;

/// <summary>What 'board card reply' adds to an error about sending the same text again.</summary>
internal static class BoardCardReplyAdvice
{
    // why: SND-BOARD-013 and SND-WAKE-005 say that this id is never taken again, and "reply_conflict:" that it holds another reply.
    // Anything else may have arrived or leaves the id usable, and only the same id is never sent twice. A bare "reply_conflict" is this id being saved right now.
    internal static string For(Error refused, string id) =>
        refused.Code == SindriErrors.ReplyNeedsNewId.Code || refused.Code == SindriErrors.WakeRequestIdReused.Code ? " (to send it again, leave out --reply-id)"
        : refused.Message.StartsWith("reply_conflict:", StringComparison.Ordinal) ? string.Empty
        : $" (to try again without sending it twice, add --reply-id {id})";
}
