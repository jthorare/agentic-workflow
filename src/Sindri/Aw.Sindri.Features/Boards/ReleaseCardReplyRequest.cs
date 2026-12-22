using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Frees an uncertain send after the conversation was checked (POST /sindri/boards/cards/{card}/reply/release). Nothing is sent: request class.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="ReplyId">The outstanding reply id; null when the text sent was not one.</param>
public sealed record ReleaseCardReplyRequest(string Card, BoardReplyId? ReplyId) : ICommand<ReplyToCardResponse>;
