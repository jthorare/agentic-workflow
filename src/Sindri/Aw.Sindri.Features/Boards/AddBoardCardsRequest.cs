using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Add up to 50 cards to a board in one call, all or none (issue 6102; POST /sindri/board-cards/many, MCP board_card_add_many).</summary>
/// <param name="Board">The board's id.</param>
/// <param name="Key">The caller's key for this call, sent again on a retry. With a card's title it names the card, so the same call adds nothing twice.</param>
/// <param name="Cards">The cards, 1 to 50.</param>
/// <param name="Column">The column of the new cards; null is the board's first.</param>
internal sealed record AddBoardCardsRequest(string Board, string Key, IReadOnlyList<NewBoardCard> Cards, string? Column = null) : ICommand<AddBoardCardsResponse>;
