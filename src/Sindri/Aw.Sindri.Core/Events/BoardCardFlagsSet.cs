using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card's flags changed.</summary>
/// <param name="Card">The card.</param>
/// <param name="HandsOff">Whether the card is out of automation.</param>
/// <param name="Version">The card's version after the change.</param>
public sealed record BoardCardFlagsSet(BoardCardId Card, bool HandsOff, long Version);
