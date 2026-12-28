using Aw.Kernel;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Core.Ledger;

/// <summary>An append that waits out a pause of the writes (issue 7057), for work that has nobody to ask it again. The entry's idempotency key makes a repeat safe.</summary>
public static class PausedAppend
{
    /// <summary>Appends <paramref name="entry"/> under the grant this process holds, after a pause under the new one.</summary>
    /// <param name="ledger">The ledger.</param>
    /// <param name="held">The lease this process holds.</param>
    /// <param name="entry">The event.</param>
    /// <param name="busyTries">How often a busy ledger (SND-LEDGER-002) is asked in all. Each try of a locked file takes 5 s, and a grant runs out after a minute of it: 20 tries reach the pause.</param>
    /// <param name="cancellationToken">Cancels the append and the wait.</param>
    /// <returns>The position, SND-API-001 when this process holds no lease and none is coming, or the ledger's error.</returns>
    public static async ValueTask<Result<LedgerAppend>> Append(ILedgerStore ledger, HeldLease held, LedgerEntry entry, int busyTries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(held);
        while (true)
        {
            await held.WhenResumed(cancellationToken).ConfigureAwait(false);
            if (held.Current is not { } grant)
            {
                if (held.IsPaused)
                {
                    continue;   // it paused just now
                }

                return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
            }

            var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsSuccess || !(Refused(held, grant, appended.Error) || (Is(appended.Error, SindriErrors.LedgerUnavailable) && --busyTries > 0)))
            {
                return appended;
            }
        }
    }

    // why: a pause began under the write, or ended and left it with the old grant; the next round waits or takes the new one
    private static bool Refused(HeldLease held, LeaseGrant grant, Error error) =>
        Is(error, SindriErrors.LeasePaused) || (Is(error, SindriErrors.LeaseStale) && held.Current?.Epoch != grant.Epoch && (held.IsPaused || held.Current is not null));

    private static bool Is(Error error, ErrorDefinition definition) => string.Equals(error.Code, definition.Code, StringComparison.Ordinal);
}
