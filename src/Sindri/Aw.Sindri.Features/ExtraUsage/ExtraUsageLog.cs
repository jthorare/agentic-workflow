using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>Writes the daily cap's events, which make an open app read again.</summary>
/// <param name="held">The lease.</param>
/// <param name="ledger">The ledger.</param>
/// <param name="events">Builds the entries.</param>
internal sealed class ExtraUsageLog(HeldLease held, ILedgerStore ledger, EventFactory events)
{
    /// <summary>Appends one event. A process without the lease writes none: telemetry.db already holds the fact.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="key">What makes it unique.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <typeparam name="TPayload">The payload's type.</typeparam>
    /// <returns>The refusal of the ledger, or null.</returns>
    internal async ValueTask<Error?> Append<TPayload>(string type, TPayload payload, string key, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return null;
        }

        var appended = await ledger.Append(events.Entry(type, payload, $"{type}:{key}"), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : null;
    }
}
