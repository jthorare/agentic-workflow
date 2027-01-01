using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards;

/// <summary>Records 'board.created' (issue 5044), keyed by the board's id: a second record of the same id writes nothing and answers the first one's sequence.</summary>
/// <param name="ledger">Appends the event.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entry.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardWriter(IBoardLedger ledger, HeldLease held, EventFactory events)
{
    /// <summary>Records the board.</summary>
    /// <param name="created">The board.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The event's sequence and the board as the views will hold it; SND-API-001 without the lease; or the append's error.</returns>
    public async ValueTask<Result<(long Sequence, BoardRow Board)>> Record(BoardCreated created, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(created);
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var entry = events.Entry(EventTypes.BoardCreated, created, $"{EventTypes.BoardCreated}:{created.Board.Value}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : (appended.Value.Sequence, new BoardRow(created.Board, created.Name, created.Columns, created.Repo, entry.Envelope.OccurredAt, AutoMove: false, ProjectKey: created.ProjectKey, Assignee: created.Assignee));
    }

    /// <summary>Records that a manual board follows a Linear user from now on.</summary>
    /// <param name="set">The board and the user.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The event's sequence, SND-API-001 without the lease, or the append's error.</returns>
    public ValueTask<Result<long>> Record(BoardAssigneeSet set, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(set);
        return Append(EventTypes.BoardAssigneeSet, set, $"{EventTypes.BoardAssigneeSet}:{set.Board.Value}", cancellationToken);
    }

    /// <summary>Records the members of a completed assignee sync.</summary>
    /// <param name="synced">The board and its cards.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The event's sequence, SND-API-001 without the lease, or the append's error.</returns>
    public ValueTask<Result<long>> Record(BoardAssigneeSynced synced, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(synced);
        return Append(EventTypes.BoardAssigneeSynced, synced, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{EventTypes.BoardAssigneeSynced}:{synced.Board.Value}:{synced.Snapshot}"), cancellationToken);
    }

    private async ValueTask<Result<long>> Append<T>(string type, T payload, string key, CancellationToken cancellationToken)
        where T : class
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var appended = await ledger.Append(events.Entry(type, payload, key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : appended.Value.Sequence;
    }
}
