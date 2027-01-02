namespace Aw.Sindri.Contracts.Boards;

/// <summary>GET /sindri/board-cards/{card}, as far as a card that left the board needs it.</summary>
/// <param name="Card">The stored card.</param>
public sealed record StoredCardView(BoardCardRowView? Card = null);
