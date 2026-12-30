using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Writes several new cards at once (issue 6102).</summary>
internal interface IBoardCardBatches
{
    /// <summary>Checks every card of the request, then adds each one that is not there yet, with its notes.</summary>
    /// <param name="board">The board.</param>
    /// <param name="request">The key, the cards and the column.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>
    /// The last recorded sequence (0 for none) and the cards in the list's order. SND-CLI-003 naming the card by its place in the list, with nothing written, when one card is
    /// refused. A failure of the store on the way leaves the cards before it, and the same call adds the rest.
    /// </returns>
    public ValueTask<Result<(long Sequence, IReadOnlyList<AddedBoardCard> Cards)>> AddMany(BoardId board, AddBoardCardsRequest request, CancellationToken cancellationToken);
}
