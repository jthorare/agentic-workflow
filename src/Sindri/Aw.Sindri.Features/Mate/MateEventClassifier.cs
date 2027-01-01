using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// The one classifier of the Mate watch (issue 5730), for live delivery and replay alike: it reads the ledger in sequence from the start up to the cutoff, so card
/// links stand as they did when each change arrived, and keeps what the events after the cursor open. The same cursor and cutoff always yield the same events.
/// </summary>
/// <param name="ledger">The ledger.</param>
/// <param name="events">Reads the payloads.</param>
/// <param name="indexes">The scratch store of one scan.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class MateEventClassifier(ILedgerReader ledger, EventFactory events, IMateScanIndexFactory indexes)
{
    /// <summary>Starts a scan that the caller moves forward and disposes.</summary>
    /// <param name="after">The cursor.</param>
    /// <returns>The scan, or why its store could not be made.</returns>
    internal Result<MateScan> Open(long after)
    {
        var opened = indexes.Open();
        return opened.IsError ? opened.Error : new MateScan(opened.Value, ledger, events, after);
    }

    /// <summary>Scans up to <paramref name="cutoff"/> and keeps what the events after <paramref name="after"/> open.</summary>
    /// <param name="after">The cursor.</param>
    /// <param name="cutoff">The last sequence that counts.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The found events, to read in pages and dispose; or why nothing may be offered.</returns>
    internal async ValueTask<Result<IMateScanIndex>> Classify(long after, long cutoff, CancellationToken cancellationToken)
    {
        var opened = indexes.Open();
        if (opened.IsError)
        {
            return opened.Error;
        }

        var index = opened.Value;
        var scanned = false;
        try
        {
#pragma warning disable CA2000 // why: disposing the scan disposes the index, which is the caller's
            var scan = new MateScan(index, ledger, events, after);
#pragma warning restore CA2000
            var failed = await scan.Advance(cutoff, cancellationToken).ConfigureAwait(false);
            scanned = failed is null;
            return failed is null ? Results.Success(index) : failed;
        }
        finally
        {
            if (!scanned)
            {
                index.Dispose();
            }
        }
    }
}
