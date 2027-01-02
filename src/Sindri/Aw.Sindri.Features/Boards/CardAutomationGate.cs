using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The per-card automation lock (boards spec REQ-9; the 'cardLock' of BoardConcurrencyFixed.tla): one semaphore per card, in the process that holds the lease. Automated work
/// takes the lock, waits for the views to reach the ledger's head through <see cref="ViewsReady.Wait"/>, reads the card and runs only when it is neither hands-off nor removed; the lock is held until the
/// work returns, so hands-off on (an owner's write, the same lock) lands before the work or after it, never in between.
/// Across a restart: the lock is memory, so a restart frees it, and what held it ended with the process. The hands-off flag is a ledger event, and every check reads it after the
/// views caught up, so a hands-off card still refuses after a restart. A card's lock is kept for the life of the process: a board has hundreds of cards, not millions.
/// </summary>
/// <param name="views">The cards.</param>
/// <param name="ledger">The ledger's head.</param>
/// <param name="progress">How far the views are.</param>
[AwService(AwServiceLifetime.Singleton, typeof(ICardAutomationGate))]
internal sealed class CardAutomationGate(IBoardViewReader views, IBoardLedger ledger, IProjectorStatus progress) : ICardAutomationGate, IDisposable
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);

    public async ValueTask<Result<T>> Automated<T>(BoardCardId card, Func<BoardCardRow, CancellationToken, ValueTask<Result<T>>> act, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var held = Lock(card);
        await held.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var read = await Fresh(views, ledger, progress, card, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            if (read.Value is not { } row)
            {
                return SindriErrors.CardNotFound.With($"No card {card.Value} (sindri board show <board> lists a board's cards)");
            }

            return row.Removed ? Removed(card)
                : row.HandsOff ? HandsOff(card)
                : await act(row, cancellationToken).ConfigureAwait(false);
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

    // why: the hands-off code, so every automated caller that already skips a hands-off card skips a removed one too
    private static Error Removed(BoardCardId card) =>
        SindriErrors.CardHandsOff.With($"The card {card.Value} was removed from its board: automation leaves it alone. Restore it with: sindri board card restore {card.Value}");

    private SemaphoreSlim Lock(BoardCardId card) => _locks.GetOrAdd(card.Value, static _ => new SemaphoreSlim(1, 1));

    /// <summary>
    /// Reads the card and the projector state from one consistent view snapshot once the views hold every recorded event.
    /// Answers SND-API-010 while rebuilding, SND-VIEW-001 while stalled, or SND-API-011 if the snapshot is still behind the ledger head.
    /// </summary>
    internal static async ValueTask<Result<BoardCardRow?>> Fresh(
        IBoardViewReader views, IBoardLedger ledger, IProjectorStatus progress, BoardCardId card, CancellationToken cancellationToken)
    {
        const string NotDone = "the card wasn't checked";
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var ready = await ViewsReady.Wait(progress, ledger, NotDone, cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var snapshot = await views.GetSnapshot<BoardCardRow>(ViewNames.BoardCards, card.Value, cancellationToken).ConfigureAwait(false);
        if (snapshot.IsError)
        {
            return snapshot.Error;
        }

        return Verified(snapshot.Value, head.Value, NotDone);
    }

    private static Result<BoardCardRow?> Verified(ViewRowSnapshot<BoardCardRow> snapshot, long head, string notDone)
    {
        if (snapshot.State is { StalledAt: not null })
        {
            return SindriErrors.ViewsStalled.With($"views stalled; {notDone}");
        }

        if (snapshot.State is { Rebuilding: true })
        {
            return SindriErrors.ViewsRebuilding.With($"views are rebuilding; {notDone}, retry in a moment");
        }

        if (head > 0 && (snapshot.State is null || snapshot.State.Cursor < head))
        {
            return SindriErrors.ViewsBehind.With($"views haven't caught up; {notDone}, retry in a moment");
        }

        return Results.Success(snapshot.Row);
    }
}
