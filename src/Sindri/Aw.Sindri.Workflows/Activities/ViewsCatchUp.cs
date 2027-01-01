using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// Runs a block again when it was refused because the views were behind the ledger, rebuilding or couldn't be updated for a moment (issue 5977). A block waits 2 s for the views
/// (<see cref="ViewsReady"/>), some of them while they hold a card's lock or the command gate; the long wait is here, with no lock held.
/// A second execution repeats no write: most blocks are refused before they write, 'board_settle' may have removed the card's worktrees already and finds none left, and an error that
/// carries an 'outcome' came back after an outside service was asked to write, or after 'board_card_move' moved its card, so it is never taken for lag. A run that ended during the wait is not run again.
/// </summary>
/// <param name="views">How far the projector is.</param>
/// <param name="ledger">The ledger, for its head.</param>
/// <param name="clock">The clock the limit runs on.</param>
internal sealed class ViewsCatchUp(IProjectorStatus views, ILedgerReader ledger, TimeProvider clock)
{
    private const string NotFinished = "the step didn't finish";

    /// <summary>How long a step waits for the views in all, from the first refusal.</summary>
    private static readonly TimeSpan _limit = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan _poll = TimeSpan.FromSeconds(1);

    /// <summary>Runs <paramref name="block"/> until it ends some other way than waiting for the views.</summary>
    /// <param name="block">One execution of the block.</param>
    /// <param name="ended">Why the run can't take another execution, read after each wait; null while it is open.</param>
    /// <param name="cancellationToken">Cancels the block and the wait.</param>
    /// <returns>The block's result, what <paramref name="ended"/> answered, or SND-VIEW-001 when the views stopped on an event or didn't catch up within the limit.</returns>
    public async Task<Result<BlockResult>> Run(Func<CancellationToken, ValueTask<Result<BlockResult>>> block, Func<CancellationToken, ValueTask<Error?>> ended, CancellationToken cancellationToken)
    {
        long? refused = null;
        while (true)
        {
            var result = await block(cancellationToken).ConfigureAwait(false);
            if (!result.IsError || !Lagging(result.Error))
            {
                return result;
            }

            var since = refused ??= clock.GetTimestamp();
            var ready = await Wait(since, cancellationToken).ConfigureAwait(false);
            if (ready.IsError)
            {
                return ready.Error;
            }

            if (await ended(cancellationToken).ConfigureAwait(false) is { } over)
            {
                return over;
            }
        }
    }

    // why: SND-VIEW-001 is also a failed read of views.db while the projector is fine; waiting for the projector can't help that one
    private bool Lagging(Error error) =>
        !Wrote(error) && (Is(error, SindriErrors.ViewsBehind) || Is(error, SindriErrors.ViewsRebuilding) || (Is(error, SindriErrors.ViewsStalled) && views.Current.Stalled));

    private static bool Wrote(Error error) => error.Extensions?.Any(static e => string.Equals(e.Key, "outcome", StringComparison.Ordinal)) == true;

    private static bool Is(Error error, ErrorDefinition definition) => string.Equals(error.Code, definition.Code, StringComparison.Ordinal);

    private async ValueTask<Result<Unit>> Wait(long since, CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var now = views.Current;
        do
        {
            if (now is { Stalled: true, StalledAt: not null })
            {
                return Stalled(now, now.StalledPhrase());
            }

            // why: a pass that failed (a locked views.db) has no event to blame and the projector tries again in a second, so it counts as behind until the limit
            if (clock.GetElapsedTime(since) >= _limit)
            {
                return Stalled(now, now.Stalled ? now.StalledPhrase()
                    : string.Create(CultureInfo.InvariantCulture, $"stalled: still at {now.Cursor} after {_limit.TotalMinutes} minutes, waiting for {head.Value}"));
            }

            await Task.Delay(_poll, clock, cancellationToken).ConfigureAwait(false);
            now = views.Current;
        }
        while (now.Stalled || now.Rebuilding || now.Cursor < head.Value);

        return Unit.Value;
    }

    private static Error Stalled(ViewsStatus status, string what) => SindriErrors.ViewsStalled.With($"views {what}; {NotFinished} (fix: {status.StalledFix()})");
}
