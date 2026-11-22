using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.MessageRowState;

/// <summary>
/// Reads a Messages row from Home's view and appends its next Home row event (messages spec §9.4, decision 13): the same event shapes Home's A2 routes will
/// write (<see cref="HomeRowDone"/>, <see cref="HomeRowSnoozed"/>, <see cref="HomeRowWoke"/>, <see cref="HomeRowRevived"/>), at the row's version + 1 and
/// keyed '&lt;type&gt;:&lt;rowId&gt;:v&lt;version&gt;' as the event catalog says, so nothing is replayed when those routes land. Only a Messages row
/// ('slack:…', the key M1i raises it under) is written here.
/// </summary>
/// <param name="view">Home's rows.</param>
/// <param name="ledger">The ledger.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entries.</param>
internal sealed class HomeRowWrites(IHomeViewReader view, ILedgerStore ledger, HeldLease held, EventFactory events)
{
    private const string MessagesSource = "slack:";

    /// <summary>The Messages row under <paramref name="id"/>.</summary>
    /// <param name="id">The row's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The row, SND-HOME-002 when Home holds none, or SND-CLI-003 for a row that is not a Messages row.</returns>
    public async ValueTask<Result<HomeRow>> Row(HomeRowId id, CancellationToken cancellationToken)
    {
        if (!id.Value.StartsWith(MessagesSource, StringComparison.Ordinal))
        {
            return SindriErrors.InvalidInput.With($"{id.Value} is not a Messages row (they start '{MessagesSource}'); Home's own rows are Home's to change");
        }

        var row = await view.Get(id, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        return row.Value is { } found ? Results.Success(found) : SindriErrors.HomeNotFound.With($"Home has no row {id.Value} yet; the Messages collector raises it");
    }

    /// <summary>Appends <paramref name="payload"/> as the row's next event.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="payload">The payload, carrying the version after the write.</param>
    /// <param name="id">The row.</param>
    /// <param name="version">The version after the write.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <typeparam name="TPayload">The payload record.</typeparam>
    /// <returns>The event's sequence (an earlier one when the same version was already written), or the ledger's error.</returns>
    public async ValueTask<Result<long>> Append<TPayload>(string type, TPayload payload, HomeRowId id, long version, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"{type}:{id.Value}:v{version}");
        var appended = await ledger.Append(events.Entry(type, payload, key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Results.Success(appended.Value.Sequence);
    }
}
