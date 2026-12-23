using Aw.Kernel;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Mate;

/// <summary>Waits on the ledger's signal until a scan holds an event, then groups what arrives within half a second (decision D6). It reads nothing while nothing is appended.</summary>
/// <param name="ledger">The ledger.</param>
/// <param name="signal">Wakes on every append.</param>
/// <param name="clock">The deadline and the window.</param>
internal sealed class MateLiveWait(ILedgerReader ledger, ILedgerSignal signal, TimeProvider clock)
{
    private static readonly TimeSpan _window = TimeSpan.FromMilliseconds(500);

    /// <summary>Moves <paramref name="scan"/> forward until it holds events.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="limit">How long to wait at most, or null.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The sequence the batch was classified up to; null when the limit passed first.</returns>
    internal async ValueTask<Result<long?>> Next(MateScan scan, TimeSpan? limit, CancellationToken cancellationToken)
    {
        var deadline = limit is { } length ? clock.GetUtcNow() + length : (DateTimeOffset?)null;
        while (true)
        {
            var scanned = await Scan(scan, cancellationToken).ConfigureAwait(false);
            if (scanned.IsError)
            {
                return scanned.Error;
            }

            if (scanned.Value.Found)
            {
                var grouped = await Grouped(scan, deadline, cancellationToken).ConfigureAwait(false);
                if (grouped.IsError || grouped.Value.Done)
                {
                    return grouped.IsError ? grouped.Error : Results.Success<long?>(grouped.Value.Head);
                }

                continue;   // everything found was taken back within the window
            }

            var left = deadline - clock.GetUtcNow();
            if (left <= TimeSpan.Zero)
            {
                return Results.Success<long?>(value: null);
            }

            _ = await signal.WaitAfter(scanned.Value.Head, left ?? Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        }
    }

    // waits one window for more events; Done is false when everything found was taken back within it, and Head is null when the limit passed
    private async ValueTask<Result<(bool Done, long? Head)>> Grouped(MateScan scan, DateTimeOffset? deadline, CancellationToken cancellationToken)
    {
        await Task.Delay(_window, clock, cancellationToken).ConfigureAwait(false);
        if (clock.GetUtcNow() > deadline)
        {
            return (true, null);
        }

        var grouped = await Scan(scan, cancellationToken).ConfigureAwait(false);
        return grouped.IsError ? grouped.Error : (grouped.Value.Found, grouped.Value.Found ? grouped.Value.Head : null);
    }

    private async ValueTask<Result<(long Head, bool Found)>> Scan(MateScan scan, CancellationToken cancellationToken)
    {
        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        if (await scan.Advance(head.Value, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        var first = scan.Read(1);
        return first.IsError ? first.Error : (head.Value, first.Value.Count > 0);
    }
}
