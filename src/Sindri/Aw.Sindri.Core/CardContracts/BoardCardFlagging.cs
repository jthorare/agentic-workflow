using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>What <see cref="IBoardCards.SetHandsOff"/> writes.</summary>
/// <param name="Card">The card.</param>
/// <param name="HandsOff">True takes the card out of automation; false puts it back.</param>
/// <param name="Version">The card version the caller saw; null writes on whatever the card is now.</param>
public sealed record BoardCardFlagging(BoardCardId Card, bool HandsOff, long? Version = null)
{
    /// <summary>Why the flag was set, for the card's history; null when the caller gave no reason.</summary>
    public string? Reason { get; init; }
}
