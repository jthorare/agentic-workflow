namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The body of POST /sindri/board-cards: adds a card to a board.</summary>
/// <param name="Board">The board's id.</param>
/// <param name="Title">The card's title.</param>
/// <param name="Column">The column to place it in, or null for the board's first column.</param>
internal sealed record AddBoardCardBody(string Board, string Title, string? Column = null);
