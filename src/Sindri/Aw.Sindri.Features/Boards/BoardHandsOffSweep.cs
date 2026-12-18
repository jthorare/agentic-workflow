using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Cancels the runs still in flight on hands-off cards (boards spec REQ-9), as part of the 'board-pr-sweep' tick. Hands-off on cancels a card's runs itself; this pass is what
/// heals the rest without the owner: a cancel that failed, a restart between the flag and the cancels, a queued run that started after its cancel failed. Each card is handled
/// with its lock held and read again under it, so a card the owner just turned back on is left alone.
/// </summary>
/// <param name="views">The cards.</param>
/// <param name="ledger">The ledger's head.</param>
/// <param name="progress">How far the views are.</param>
/// <param name="gate">The cards' locks.</param>
/// <param name="runs">Cancels a card's runs.</param>
internal sealed class BoardHandsOffSweep(IViewReader views, ILedgerStore ledger, IProjectorStatus progress, ICardAutomationGate gate, BoardCardRunStop runs)
{
    /// <summary>Who the cancelled runs' events name.</summary>
    internal const string By = "service:board-pr-sweep";

    /// <summary>Cancels every run in flight on a hands-off card.</summary>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>How many runs it cancelled and how many it could not; an error only when the cards can't be read.</returns>
    public async ValueTask<Result<(int Cancelled, int Left)>> Run(CancellationToken cancellationToken)
    {
        var cards = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.HandsOff, "1", cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return cards.Error;
        }

        var cancelled = 0;
        var left = 0;
        foreach (var card in cards.Value)
        {
            var stopped = await gate.Owner(card.Id, ct => Stop(card, ct), cancellationToken).ConfigureAwait(false);
            if (stopped.IsError)
            {
                return stopped.Error;
            }

            cancelled += stopped.Value.Cancelled.Count;
            left += stopped.Value.StillRunning.Count + (stopped.Value.Unread is null ? 0 : 1);
        }

        return (cancelled, left);
    }

    // with the lock held: wait for the views to hold every recorded event, then read the card as it is now; one the owner turned back on keeps its runs
    private async ValueTask<Result<BoardCardRunsStopped>> Stop(BoardCardRow listed, CancellationToken cancellationToken)
    {
        var ready = await ViewsReady.Wait(progress, ledger, "the card's runs weren't checked", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var now = await views.Get<BoardCardRow>(ViewNames.BoardCards, listed.Id.Value, cancellationToken).ConfigureAwait(false);
        if (now.IsError)
        {
            return now.Error;
        }

        return now.Value is { HandsOff: true } ? await runs.Stop(listed.Id, By, cancellationToken).ConfigureAwait(false) : new BoardCardRunsStopped([], []);
    }
}
