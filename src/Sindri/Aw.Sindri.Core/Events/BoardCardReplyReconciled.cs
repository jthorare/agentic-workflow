using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>board.card.reply.reconciled private ledger payload.</summary>
/// <param name="Card">Card.</param>
/// <param name="ReplyId">ReplyId.</param>
/// <param name="Caller">Caller.</param>
/// <param name="Launch">Launch.</param>
/// <param name="Route">Route.</param>
/// <param name="Target">Target.</param>
/// <param name="RequestSequence">RequestSequence.</param>
public sealed record BoardCardReplyReconciled(BoardCardId Card, BoardReplyId ReplyId, string Caller, string Launch, string Route, string Target, long RequestSequence);
