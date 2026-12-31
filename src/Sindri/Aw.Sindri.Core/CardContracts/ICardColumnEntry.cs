using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Which stay in which column a card is in now: a waiting skill line of an earlier one is dropped. Whoever counts entries supplies it.</summary>
public interface ICardColumnEntry
{
    /// <summary>The card's current entry.</summary>
    /// <param name="card">The card, read under its lock.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The entry.</returns>
    public ValueTask<Result<CardColumnEntry>> Current(BoardCardDetail card, CancellationToken cancellationToken);
}
