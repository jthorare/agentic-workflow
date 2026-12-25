using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A message that waits for the card's agent.</summary>
/// <param name="ReplyId">The id the caller sent it with.</param>
/// <param name="Note">A sentence for the person.</param>
public sealed record CardReplyWaiting(BoardReplyId ReplyId, string Note);
