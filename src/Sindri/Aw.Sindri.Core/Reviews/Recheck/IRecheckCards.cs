using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>Reads a board card's current row from the committed record, not a lagging view.</summary>
public interface IRecheckCards
{
    /// <summary>The card's row, or null when it is gone.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The row.</returns>
    public ValueTask<Result<BoardCardRow?>> Read(BoardCardId card, CancellationToken cancellationToken);
}
