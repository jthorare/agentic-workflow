using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Frees an uncertain send after the conversation was checked (POST /sindri/boards/cards/{card}/reply/release). Nothing is sent: request class.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Reply">The outstanding reply id.</param>
public sealed record ReleaseCardReplyRequest(string Card, string Reply) : ICommand<ReplyToCardResponse>;
