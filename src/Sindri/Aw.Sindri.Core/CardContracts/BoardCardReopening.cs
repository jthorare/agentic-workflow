using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>What <see cref="IBoardCards.Reopen"/> writes.</summary>
/// <param name="Card">The card.</param>
/// <param name="Reason">Why, one line.</param>
/// <param name="RevertPr">The PR that reverted the card's fix ('owner/name#42'), or null.</param>
/// <param name="Version">The card version the caller saw; null writes on whatever the card is now.</param>
public sealed record BoardCardReopening(BoardCardId Card, string Reason, string? RevertPr = null, long? Version = null);
