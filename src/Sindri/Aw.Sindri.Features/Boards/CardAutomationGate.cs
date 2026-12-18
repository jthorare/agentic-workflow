using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The per-card automation lock (boards spec REQ-9; the 'cardLock' of BoardConcurrencyFixed.tla): one semaphore per card, in the process that holds the lease. Automated work
/// takes the lock, waits for the views to reach the ledger's head through <see cref="ViewsReady.Wait"/>, reads the card and runs only when it is not hands-off; the lock is held until the
/// work returns, so hands-off on (an owner's write, the same lock) lands before the work or after it, never in between.
/// Across a restart: the lock is memory, so a restart frees it, and what held it ended with the process. The hands-off flag is a ledger event, and every check reads it after the
/// views caught up, so a hands-off card still refuses after a restart. A card's lock is kept for the life of the process: a board has hundreds of cards, not millions.
/// </summary>
/// <param name="views">The cards.</param>
/// <param name="ledger">The ledger's head.</param>
/// <param name="progress">How far the views are.</param>
internal sealed class CardAutomationGate(IViewReader views, ILedgerStore ledger, IProjectorStatus progress) : ICardAutomationGate, IDisposable
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    public async ValueTask<Result<T>> Automated<T>(BoardCardId card, Func<BoardCardRow, CancellationToken, ValueTask<Result<T>>> act, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var held = Lock(card);
        await held.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var read = await Fresh(card, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            if (read.Value is not { } row)
            {
                return SindriErrors.CardNotFound.With($"No card {card.Value} (sindri board show <board> lists a board's cards)");
            }

            return row.HandsOff ? HandsOff(card) : await act(row, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = held.Release();
        }
    }

    public async ValueTask<Result<T>> Owner<T>(BoardCardId card, Func<CancellationToken, ValueTask<Result<T>>> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        var held = Lock(card);
        await held.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await write(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = held.Release();
        }
    }

    public void Dispose()
    {
        foreach (var held in _locks.Values)
        {
            held.Dispose();
        }
    }

    /// <summary>The refusal of automated work on a hands-off card.</summary>
    /// <param name="card">The card.</param>
    /// <returns>SND-BOARD-003 with the owner's way back.</returns>
    internal static Error HandsOff(BoardCardId card) =>
        SindriErrors.CardHandsOff.With($"The card {card.Value} is hands-off: automation does not start on it, move it or change it. The owner turns it back on with: sindri board card hands-off {card.Value} --off");

    private SemaphoreSlim Lock(BoardCardId card) => _locks.GetOrAdd(card.Value, static _ => new SemaphoreSlim(1, 1));

    // the card once the views hold every recorded event; answers SND-API-010 while rebuilding or SND-VIEW-001 while stalled
    private async ValueTask<Result<BoardCardRow?>> Fresh(BoardCardId card, CancellationToken cancellationToken)
    {
        var ready = await ViewsReady.Wait(progress, ledger, "the card wasn't checked", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var row = await views.Get<BoardCardRow>(ViewNames.BoardCards, card.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError || row.Value is not null ? row : await ConfirmAbsent(cancellationToken).ConfigureAwait(false);
    }

    // a rebuild or stall that began between Wait and Get can wipe view_board_cards before the cursor resets: never turn it into SND-CARD-404
    private async ValueTask<Result<BoardCardRow?>> ConfirmAbsent(CancellationToken cancellationToken)
    {
        var after = await ViewsReady.Wait(progress, ledger, "the card wasn't checked", cancellationToken).ConfigureAwait(false);
        if (after.IsError)
        {
            return after.Error;
        }

        var state = await views.State(cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        if (state.Value is { StalledAt: not null })
        {
            return SindriErrors.ViewsStalled.With("views stalled; the card wasn't checked");
        }

        return state.Value is { Rebuilding: true }
            ? SindriErrors.ViewsRebuilding.With("views are rebuilding; the card wasn't checked, retry in a moment")
            : Results.Success<BoardCardRow?>(value: null);
    }
}
