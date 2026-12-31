using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Writes a card's notes, priority, due date and labels.</summary>
public interface IBoardCardDetails
{
    /// <summary>Records the fields that differ. It keeps the card's version: these fields decide no move.</summary>
    /// <param name="details">The card and its fields.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The card. SND-CARD-404 for an unknown card; invalid input for a field over its limit.</returns>
    public ValueTask<Result<BoardCardWritten>> SetDetails(BoardCardDetailing details, CancellationToken cancellationToken);
}
