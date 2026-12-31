using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The card the pasted text stands for.</summary>
/// <param name="Card">The card the board has for the issue, or the id the new one gets.</param>
/// <param name="Add">The card to add; null when the board has one.</param>
/// <param name="Hold">Why the card goes hands-off when it is added or brought back, or null.</param>
public sealed record Named(BoardCardId Card, BoardCardUpsert? Add, string? Hold);
