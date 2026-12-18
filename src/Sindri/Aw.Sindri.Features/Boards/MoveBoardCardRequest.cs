using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Move a card to another column by hand (POST /sindri/board-cards/move, 'sindri board card move'; boards spec REQ-9): desk class, the owner's, also on a hands-off card.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Column">The column, one of the card's board; the match ignores case.</param>
/// <param name="Version">The card version the caller saw; a card that moved on is SND-CARD-409. Null skips the check.</param>
internal sealed record MoveBoardCardRequest(string Card, string Column, long? Version = null) : ICommand<BoardCardResponse>;
