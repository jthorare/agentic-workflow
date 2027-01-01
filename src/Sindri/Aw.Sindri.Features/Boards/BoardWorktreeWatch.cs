using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Keeps 'view_worktrees' in step with the registry and the stored PR records (issue 5328), on every 'board-pr-sweep' tick. It records 'worktree.tracked' for a registered
/// worktree with no row (one made before the events existed, or whose event the ledger refused), 'worktree.released' for a row whose worktree left the registry, and
/// 'worktree.pr.bound' when an open PR comes from a worktree's branch in the same repo (<see cref="WorktreeTrackingRules"/>). It removes no tree and calls no forge.
/// A pass waits for the views: while they start, rebuild, stall or lag the ledger it does nothing, so it never decides again on what its last pass recorded.
/// </summary>
/// <param name="views">The tracked rows.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="registry">The worktrees Sindri made.</param>
/// <param name="heads">The open PRs with their head repo and branch.</param>
/// <param name="repos">The 'owner/name' of a checkout.</param>
/// <param name="events">Writes the events.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardWorktreeWatch(IBoardViewReader views, IProjectorStatus status,
    IWorktreeRegistry registry, IOpenPrHeads heads, BoardRepos repos, WorktreeEvents events)
{
    /// <summary>Runs one pass.</summary>
    /// <param name="run">The service's run.</param>
    /// <param name="cancellationToken">Cancels the reads and the appends.</param>
    /// <returns>What was recorded, or the first error.</returns>
    public async ValueTask<Result<WorktreeChanges>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (status.Current is not { Starting: false, Rebuilding: false, Stalled: false } fresh || fresh.Cursor < fresh.LedgerHead)
        {
            return WorktreeChanges.None;
        }

        // why: the rows before the registry. A row comes after its registry record, so a tree made between the two reads is never taken for a removed one
        var read = await views.List<WorktreeRow>(ViewNames.Worktrees, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var rows = read.Value.ToDictionary(static r => r.Id.Value, StringComparer.Ordinal);
        var registered = await registry.Known(cancellationToken).ConfigureAwait(false);
        var released = await Release(rows, registered?.Select(static w => w.Ref).ToHashSet(StringComparer.Ordinal), run, cancellationToken).ConfigureAwait(false);
        if (released.IsError)
        {
            return released.Error;
        }

        var tracked = await Track(rows, registered ?? [], run, cancellationToken).ConfigureAwait(false);
        if (tracked.IsError)
        {
            return tracked.Error;
        }

        var bound = await Bind([.. rows.Values], run, cancellationToken).ConfigureAwait(false);
        return bound.IsError ? bound.Error : new WorktreeChanges(tracked.Value, bound.Value, released.Value);
    }

    private async ValueTask<Result<int>> Release(Dictionary<string, WorktreeRow> rows, HashSet<string>? registered, ScheduledRun run, CancellationToken cancellationToken)
    {
        var released = 0;
        foreach (var gone in WorktreeTrackingRules.Gone([.. rows.Values], registered))
        {
            var recorded = await events.Released(gone, run.Grant, cancellationToken).ConfigureAwait(false);
            if (recorded.IsError)
            {
                return recorded.Error;
            }

            _ = rows.Remove(gone.Id.Value);
            released += recorded.Value ? 1 : 0;
        }

        return released;
    }

    // adds the new rows to 'rows', so a tree tracked in this pass can be bound in it too
    private async ValueTask<Result<int>> Track(Dictionary<string, WorktreeRow> rows, IReadOnlyList<ManagedWorktree> registered, ScheduledRun run, CancellationToken cancellationToken)
    {
        var tracked = 0;
        foreach (var worktree in registered.Where(w => WorktreeTrackingRules.NeedsTracking(w.CreatedAt, rows.GetValueOrDefault(w.Ref))))
        {
            if (await repos.Of(worktree.RepoRoot, cancellationToken).ConfigureAwait(false) is not { } repo)
            {
                continue;
            }

            var recorded = await events.Tracked(worktree, repo, run.Grant, cancellationToken).ConfigureAwait(false);
            if (recorded.IsError)
            {
                return recorded.Error;
            }

            if (recorded.Value is { } row)
            {
                rows[worktree.Ref] = row;
                tracked++;
            }
        }

        return tracked;
    }

    private async ValueTask<Result<int>> Bind(IReadOnlyList<WorktreeRow> rows, ScheduledRun run, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return 0;
        }

        var open = await heads.Open(cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var bound = 0;
        foreach (var row in rows)
        {
            if (open.Value is not { } known || WorktreeTrackingRules.PrFor(row, known) is not { } pr)
            {
                continue;
            }

            var recorded = await events.Bound(row.Id, pr, run.Slot, run.Grant, cancellationToken).ConfigureAwait(false);
            if (recorded.IsError)
            {
                return recorded.Error;
            }

            bound += recorded.Value ? 1 : 0;
        }

        return bound;
    }
}
