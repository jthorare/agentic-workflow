namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>GET /sindri/board-cards/{card}, as far as a card that left the board needs it.</summary>
/// <param name="Card">The stored card.</param>
internal sealed record StoredCardView(BoardCardRowView? Card = null);
