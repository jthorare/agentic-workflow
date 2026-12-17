using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card moved to another column.</summary>
/// <param name="Card">The card.</param>
/// <param name="Column">The new column.</param>
/// <param name="Version">The card's version after the move.</param>
public sealed record BoardCardMoved(BoardCardId Card, string Column, long Version);
