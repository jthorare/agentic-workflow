using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>One card with its links and history (GET /sindri/board-cards/{card}, 'sindri board card show'; issue 5247): request class.</summary>
/// <param name="Card">The card's id.</param>
public sealed record GetBoardCardRequest(string Card) : IQuery<GetBoardCardResponse>;
