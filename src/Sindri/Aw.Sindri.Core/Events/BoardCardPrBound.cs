using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card was bound to a PR, or unbound.</summary>
/// <param name="Card">The card.</param>
/// <param name="PrimaryPr">The PR ('owner/name#42'), or null to unbind.</param>
/// <param name="Version">The card's version after the change.</param>
public sealed record BoardCardPrBound(BoardCardId Card, string? PrimaryPr, long Version);
