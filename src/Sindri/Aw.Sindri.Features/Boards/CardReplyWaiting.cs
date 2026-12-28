using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A message that waits for the card's agent.</summary>
/// <param name="ReplyId">The id the caller sent it with.</param>
/// <param name="Note">A sentence for the person.</param>
/// <param name="Text">The first 80 characters of the message. Untrusted text.</param>
/// <param name="From">'owner', 'phone' or the sender's caller id.</param>
public sealed record CardReplyWaiting(BoardReplyId ReplyId, string Note, string Text, string From)
{
    /// <summary>When it was sent, as 'agent.waiting[].at' says.</summary>
    public DateTimeOffset At { get; init; }
}
