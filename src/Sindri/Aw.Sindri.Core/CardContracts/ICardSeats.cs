using Aw.Kernel;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Reads the seat of a card (issue 6030; docs/teams/linux/seams.md section 2). A read: it starts nothing.</summary>
public interface ICardSeats
{
    /// <summary>The seat: who works on the card, where typed text goes now, and what waits for the agent.</summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The seat. A case that is not built has the route 'none' and the refusal SND-WAKE-099, never 'wake'.</returns>
    public ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken);
}
