using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Taking a card off its board, or putting it back.</summary>
/// <param name="Card">The card.</param>
/// <param name="Archived">True to take it off, false to put it back.</param>
/// <param name="Version">The card version the caller saw; null skips the check.</param>
/// <param name="Hold">On a restore, why hands-off goes on with it; null leaves hands-off as it is.</param>
public sealed record BoardCardArchiving(BoardCardId Card, bool Archived, long? Version = null, string? Hold = null);
