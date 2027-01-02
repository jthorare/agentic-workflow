using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Records what a person decides about a card's proof.</summary>
/// <param name="ledger">The ledger.</param>
/// <param name="held">This process's lease.</param>
/// <param name="events">Makes the entries.</param>
internal sealed class BoardProofLedger(ILedgerStore ledger, HeldLease held, EventFactory events)
{
    /// <summary>Whether this process may write at all.</summary>
    /// <returns>The refusal, or null.</returns>
    internal Error? Problem() => held.Current is null ? BoardBindings.NotRunning() : null;

    /// <summary>Appends one event. The ledger's head is part of its key, so the same decision can be made again later.</summary>
    /// <typeparam name="T">The payload's type.</typeparam>
    /// <param name="type">The event's type.</param>
    /// <param name="key">What the decision is about.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or why nothing was written.</returns>
    internal async ValueTask<Result<Unit>> Append<T>(string type, string key, T payload, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var head = await ledger.Head(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var entry = events.Entry(type, payload, string.Create(CultureInfo.InvariantCulture, $"{type}:{key}:{head.Value}"));
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}
