using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>board.card.reply.rejected private ledger payload.</summary>
/// <param name="Card">Card.</param>
/// <param name="ReplyId">ReplyId.</param>
/// <param name="Caller">Caller.</param>
/// <param name="Launch">Launch.</param>
/// <param name="Route">Route.</param>
/// <param name="Target">Target.</param>
/// <param name="RequestSequence">RequestSequence.</param>
/// <param name="Code">Code.</param>
public sealed record BoardCardReplyRejected(BoardCardId Card, BoardReplyId ReplyId, string Caller, string Launch, string Route, string Target, long RequestSequence, string Code);
