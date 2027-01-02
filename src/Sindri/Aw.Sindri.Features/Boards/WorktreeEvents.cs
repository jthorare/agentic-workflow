using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The one writer of the 'worktree.*' events (issue 5328). The keys name the fact and not the writer, so the create command and the 'board-pr-sweep' service recording the same one
/// write it once. A worktree's id comes from its path, so 'tracked' is keyed by when the registry says the tree was made, and 'released' by when the released row was tracked: a tree
/// made again at the same path gets events of its own. A binding is keyed by the slot of the service's run, so a replayed slot writes nothing.
/// </summary>
/// <param name="ledger">Appends the events.</param>
/// <param name="events">Builds the entries.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class WorktreeEvents(IBoardLedger ledger, EventFactory events)
{
    /// <summary>Records 'worktree.tracked'.</summary>
    /// <param name="worktree">The registry's record.</param>
    /// <param name="repo">The repo (owner/name).</param>
    /// <param name="grant">The lease.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The row the views will hold, null when the event was there already or the record's id isn't a worktree id; or the append's error.</returns>
    public async ValueTask<Result<WorktreeRow?>> Tracked(ManagedWorktree worktree, string repo, LeaseGrant grant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        if (!WorktreeId.TryFrom(worktree.Ref, out var id))
        {
            return Results.Success<WorktreeRow?>(value: null);   // why: the registry is a file a hand may have edited
        }

        var entry = events.Entry(EventTypes.WorktreeTracked, new WorktreeTracked(id, repo, worktree.Path, worktree.Branch, Session: null, Card: null, PrimaryPr: null),
            $"{EventTypes.WorktreeTracked}:{id.Value}:{Ticks(worktree.CreatedAt)}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError
            ? appended.Error
            : Results.Success(appended.Value.AlreadyRecorded ? null : new WorktreeRow(id, repo, worktree.Path, worktree.Branch, Session: null, Card: null, PrimaryPr: null, Reclaimable: false, entry.Envelope.OccurredAt));
    }

    /// <summary>Records 'worktree.pr.bound'.</summary>
    /// <param name="worktree">The worktree.</param>
    /// <param name="pr">The PR ('owner/name#42').</param>
    /// <param name="slot">The slot of the run that binds it.</param>
    /// <param name="grant">The lease.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>Whether it was new, or the append's error.</returns>
    public ValueTask<Result<bool>> Bound(WorktreeId worktree, string pr, DateTimeOffset slot, LeaseGrant grant, CancellationToken cancellationToken) =>
        Append(events.Entry(EventTypes.WorktreePrBound, new WorktreePrBound(worktree, pr), $"{EventTypes.WorktreePrBound}:{worktree.Value}:{Ticks(slot)}"), grant, cancellationToken);

    /// <summary>Records 'worktree.released' for the tree <paramref name="row"/> is about.</summary>
    /// <param name="row">The views' row.</param>
    /// <param name="grant">The lease.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>Whether it was new, or the append's error.</returns>
    public ValueTask<Result<bool>> Released(WorktreeRow row, LeaseGrant grant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        return Append(events.Entry(EventTypes.WorktreeReleased, new WorktreeReleased(row.Id), $"{EventTypes.WorktreeReleased}:{row.Id.Value}:{Ticks(row.CreatedAt)}"), grant, cancellationToken);
    }

    /// <summary>Records 'collision.detected'. Keyed by the pair, the sorted files with the Terraform root, and the severity, so a tick that finds the same overlap again writes nothing.</summary>
    /// <param name="collision">What the rules found, with the repo and the two worktree ids.</param>
    /// <param name="grant">The lease.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>Whether it was new, or the append's error.</returns>
    public ValueTask<Result<bool>> Collided(WorktreeCollisionDetected collision, LeaseGrant grant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(collision);
        var set = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', [collision.TerraformRoot ?? "-", .. collision.Files.Order(StringComparer.Ordinal)])))).ToLowerInvariant()[..16];
        var key = $"{EventTypes.CollisionDetected}:{collision.First.Value}:{collision.Second.Value}:{set}:{collision.Severity.ToString().ToLowerInvariant()}";
        return Append(events.Entry(EventTypes.CollisionDetected, collision with { Files = [.. collision.Files.Order(StringComparer.Ordinal)] }, key), grant, cancellationToken);
    }

    private async ValueTask<Result<bool>> Append(LedgerEntry entry, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : !appended.Value.AlreadyRecorded;
    }

    private static string Ticks(DateTimeOffset at) => at.UtcTicks.ToString(CultureInfo.InvariantCulture);
}
