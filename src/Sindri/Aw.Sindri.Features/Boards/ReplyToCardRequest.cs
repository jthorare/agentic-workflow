using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Sends one reply from a card (POST /sindri/boards/cards/{card}/reply, 'sindri board card reply'): request class.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="ReplyId">A new lower-case UUID; repeating it never sends twice. Null when the text sent was not one.</param>
/// <param name="Text">The reply.</param>
/// <param name="ExpectedVersion">The card version the sender saw.</param>
/// <param name="ExpectedTarget">The target token the sender saw.</param>
public sealed record ReplyToCardRequest(string Card, BoardReplyId? ReplyId, string Text, long ExpectedVersion, string ExpectedTarget) : ICommand<ReplyToCardResponse>;
