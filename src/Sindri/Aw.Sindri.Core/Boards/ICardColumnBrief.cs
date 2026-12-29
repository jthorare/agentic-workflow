using Aw.Kernel;

namespace Aw.Sindri.Core.Boards;

/// <summary>What a card's column tells the card's agent: the guidance and the workflows the column lists (issue 6858).</summary>
public interface ICardColumnBrief
{
    /// <summary>The brief of the column the card is in now.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The brief, or null when no rule that is on holds for the card in its column.</returns>
    public ValueTask<Result<CardColumnBrief?>> Current(BoardCardDetail card, CancellationToken cancellationToken);
}
