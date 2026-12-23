using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.StopProcess;

/// <summary>Writes 'process.stopped', once per lease epoch.</summary>
/// <param name="ledger">The ledger.</param>
/// <param name="events">Builds the event.</param>
internal sealed class StopRecord(ILedgerStore ledger, EventFactory events)
{
    /// <summary>Appends the stop under the grant.</summary>
    /// <param name="grant">The lease still held.</param>
    /// <param name="reason">Why the process stops.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The stored event.</returns>
    internal async ValueTask<Result<LedgerAppend>> Append(LeaseGrant grant, StopReason reason, CancellationToken cancellationToken)
    {
        var entry = events.Entry(EventTypes.ProcessStopped, new ProcessStopped(grant.Holder.Pid, grant.Epoch, reason),
            string.Create(CultureInfo.InvariantCulture, $"{EventTypes.ProcessStopped}:{grant.Epoch}"));
        return await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
    }
}
