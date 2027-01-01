using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'board_card_move' node asks <see cref="IBoardWritePort"/> to move.</summary>
/// <param name="Card">The card id.</param>
/// <param name="Column">The column to move it to, one of its board's.</param>
public sealed record BoardCardToMove(BoardCardId Card, string Column);
