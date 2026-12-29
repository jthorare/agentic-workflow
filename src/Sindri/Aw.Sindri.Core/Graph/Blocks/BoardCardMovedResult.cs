using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Where <see cref="IBoardWritePort.MoveCard"/> left the card.</summary>
/// <param name="CardId">The card id.</param>
/// <param name="Column">The card's column after the move.</param>
/// <param name="Version">The card's version after the move.</param>
/// <param name="Changed">True when the card moved; false when it was already in that column.</param>
public sealed record BoardCardMovedResult(BoardCardId CardId, string Column, long Version, bool Changed);
