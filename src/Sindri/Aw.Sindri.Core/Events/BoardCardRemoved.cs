using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card was removed from its board.</summary>
/// <param name="Card">The card.</param>
public sealed record BoardCardRemoved(BoardCardId Card);
