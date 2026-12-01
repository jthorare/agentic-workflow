using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.HomeWrites;

/// <summary>
/// Appends one owner write on a Home row ('home.row.done', '.revived'; home spec §5.4) under the lease this process holds. A collector pass writes through <see cref="HomeRowWriter"/>
/// with its own grant; an owner's write has no scheduled run, so it is fenced by the held lease and refused with SND-API-001 when the control plane holds none.
/// </summary>
/// <param name="ledger">The ledger.</param>
/// <param name="events">Builds the entry.</param>
/// <param name="held">The lease this process holds.</param>
public sealed class HomeOwnerWriter(ILedgerStore ledger, EventFactory events, HeldLease held)
{
    /// <summary>Appends one event.</summary>
    /// <typeparam name="TPayload">The payload type.</typeparam>
    /// <param name="type">The event type.</param>
    /// <param name="payload">What changed.</param>
    /// <param name="key">The idempotency key.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or why the lease or the append refused.</returns>
    public async ValueTask<Result<Unit>> Append<TPayload>(string type, TPayload payload, string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(key);
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var appended = await ledger.Append(events.Entry(type, payload, key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}
