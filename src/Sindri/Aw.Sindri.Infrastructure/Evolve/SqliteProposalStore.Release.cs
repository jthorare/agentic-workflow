using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Infrastructure.Ledger;

namespace Aw.Sindri.Infrastructure.Evolve;

/// <summary>The owner's release of a held proposal, and the gate's conditional stage write.</summary>
internal sealed partial class SqliteProposalStore
{
    public async ValueTask<Result<StoredProposal>> Release(ProposalId id, string actor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var found = await Rows(begun.Value, ById(id), cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return found.Error;
            }

            if (found.Value.Count == 0)
            {
                return SindriErrors.ProposalNotFound.With(id.Value);
            }

            if (found.Value[0].State != ProposalState.Held)
            {
                return SindriErrors.ProposalNotReleasable.With($"{id.Value} is {ProposalSql.Name(found.Value[0].State)}");
            }

            var now = clock.GetUtcNow();
            var update = new SqlStatement(
                "UPDATE proposal SET state = $state, attempts = 0, held_by = NULL, released_by = $by, released_at = $at, updated_at = $at WHERE id = $id",
                c => c.Bind("$state", ProposalSql.Name(ProposalState.Proposed)).Bind("$by", actor).Bind("$at", ProposalSql.Stamp(now)).Bind("$id", id.Value),
                $"proposal {id.Value}");
            var written = await LeaseReads.WriteAndCommit(begun.Value, update, cancellationToken).ConfigureAwait(false);
            return written.IsError
                ? written.Error
                : found.Value[0] with { State = ProposalState.Proposed, Attempts = 0, HeldBy = null, ReleasedBy = actor, ReleasedAt = now, UpdatedAt = now };
        }
    }

    // why: the UPDATE matches the row the gate read (state, attempts and updated_at), so a hold or reject that landed in between changes no row and the gate's write is dropped
    public async ValueTask<Result<StageResult>> Stage(ProposalId id, StoredProposal readAs, StageOutcome outcome, LeakLayer? heldBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(readAs);
        ArgumentNullException.ThrowIfNull(outcome);
        if (!ProposalStates.CanStage(readAs.State, readAs.Attempts) || outcome.State is not (ProposalState.Staged or ProposalState.Held))
        {
            return SindriErrors.InvalidInput.With($"proposal {id.Value} can't be staged from {ProposalSql.Name(readAs.State)} to {ProposalSql.Name(outcome.State)} (only a proposed one, or a held one with attempts left, may be)");
        }

        var begun = await Begin(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var now = clock.GetUtcNow();
            var update = StageUpdate(id, readAs, outcome, heldBy, now);
            var written = await SqliteQueries.Execute(begun.Value, update, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return LedgerDatabase.Translate(written.Error);
            }

            return await Settle(begun.Value, id, written.Value, cancellationToken).ConfigureAwait(false);
        }
    }

    // why: reads the row as it stands; when nothing changed the session closes without a commit
    private static async ValueTask<Result<StageResult>> Settle(SqliteUnitOfWork session, ProposalId id, int changed, CancellationToken cancellationToken)
    {
        var current = await Rows(session, ById(id), cancellationToken).ConfigureAwait(false);
        if (current.IsError)
        {
            return current.Error;
        }

        if (current.Value.Count == 0)
        {
            return SindriErrors.ProposalNotFound.With(id.Value);
        }

        if (changed == 0)
        {
            return new StageResult(Applied: false, current.Value[0]);   // why: nothing changed, so the session closes without a commit
        }

        var committed = await session.Commit(cancellationToken).ConfigureAwait(false);
        return committed.IsError ? LedgerDatabase.Translate(committed.Error) : new StageResult(Applied: true, current.Value[0]);
    }

    private static SqlStatement StageUpdate(ProposalId id, StoredProposal readAs, StageOutcome outcome, LeakLayer? heldBy, DateTimeOffset now) => new(
        "UPDATE proposal SET state = $state, attempts = $attempts, held_by = $heldBy, updated_at = $at " +
        "WHERE id = $id AND state = $readState AND attempts = $readAttempts AND updated_at = $readUpdatedAt",
        c => c.Bind("$state", ProposalSql.Name(outcome.State)).Bind("$attempts", outcome.Attempts).Bind("$heldBy", heldBy is { } layer ? ProposalSql.Name(layer) : null)
            .Bind("$at", ProposalSql.Stamp(now)).Bind("$id", id.Value).Bind("$readState", ProposalSql.Name(readAs.State))
            .Bind("$readAttempts", readAs.Attempts).Bind("$readUpdatedAt", ProposalSql.Stamp(readAs.UpdatedAt)),
        $"proposal {id.Value}");
}
