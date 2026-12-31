using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>
/// The per-card automation lock (port; boards spec REQ-9, the 'cardLock' of BoardConcurrencyFixed.tla). One holder per card at a time: an automated start or move, or an
/// owner's write. The hands-off check and the work it guards are one step, so a run can't start, and an automated move can't land, between "is the card hands-off?" and the
/// work. The lock lives in the process that holds the lease; the hands-off flag it reads is a ledger event, so the refusal survives a restart.
/// </summary>
public interface ICardAutomationGate
{
    /// <summary>Runs automated work on a card with the card's lock held: a workflow start, an automated move, an MCP mutation.</summary>
    /// <typeparam name="T">What the work answers.</typeparam>
    /// <param name="card">The card.</param>
    /// <param name="act">The work, given the card as the views hold it once they reached the ledger's head. It runs only when the card is not hands-off, and the lock is held until it returns.</param>
    /// <param name="cancellationToken">Cancels the wait for the lock and the work.</param>
    /// <returns>What <paramref name="act"/> answered; SND-BOARD-003 when the card is hands-off (the work did not run), SND-CARD-404 for an unknown card.</returns>
    public ValueTask<Result<T>> Automated<T>(BoardCardId card, Func<BoardCardRow, CancellationToken, ValueTask<Result<T>>> act, CancellationToken cancellationToken);

    /// <summary>Runs an owner's write on a card with the card's lock held: hands-off on or off, a manual move. It waits for automated work in flight on that card.</summary>
    /// <typeparam name="T">What the write answers.</typeparam>
    /// <param name="card">The card.</param>
    /// <param name="write">The write. The owner may write a hands-off card, so nothing is checked here.</param>
    /// <param name="cancellationToken">Cancels the wait for the lock and the write.</param>
    /// <returns>What <paramref name="write"/> answered.</returns>
    public ValueTask<Result<T>> Owner<T>(BoardCardId card, Func<CancellationToken, ValueTask<Result<T>>> write, CancellationToken cancellationToken);
}
