using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>board.card.reply.requested private ledger payload.</summary>
/// <param name="Card">Card.</param>
/// <param name="ReplyId">ReplyId.</param>
/// <param name="Caller">Caller.</param>
/// <param name="Launch">Launch.</param>
/// <param name="Route">Route.</param>
/// <param name="Target">Target.</param>
/// <param name="Fingerprint">Fingerprint.</param>
/// <param name="ExpectedVersion">ExpectedVersion.</param>
/// <param name="ExpectedTarget">ExpectedTarget.</param>
public sealed record BoardCardReplyRequested(BoardCardId Card, BoardReplyId ReplyId, string Caller, string Launch, string Route, string Target, string Fingerprint, long ExpectedVersion, string ExpectedTarget);
