using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The 'board-pr-sweep' service (D14): every five minutes it looks for tracked worktrees bound to a PR that closed, and records 'board.pr.closed' naming them, so they turn
/// reclaimable and the worktree sweep may remove the clean ones (never forced). A PR counts as closed only when Context holds a stored record of it in state Closed or Merged, and
/// the GitHub source is usable, has finished a full read and did not fail its last pull. A PR with no stored record (just opened, older than the index window, or of a repo the
/// source doesn't store) is not known and keeps its worktree; a source that is down closes nothing. Only bound worktrees are released here, and a PR is bound only from its own repo, never when
/// its head is a fork, so the same-repo rule (<see cref="BoardPrCloseRules"/>) has nothing to act on in this pass.
/// </summary>
/// <param name="views">The tracked worktrees.</param>
/// <param name="index">Which bound PRs a stored record says closed, when the GitHub source can be trusted to say so.</param>
/// <param name="ledger">Records the events.</param>
/// <param name="events">Builds the entries.</param>
/// <param name="worktrees">Tracks the registered worktrees, binds them to their open PRs and drops the removed ones (issue 5328).</param>
internal sealed class BoardPrSweepService(IViewReader views, IOpenPrIndex index, ILedgerStore ledger, EventFactory events, BoardWorktreeWatch worktrees) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Marks the tracked worktrees of a closed PR reclaimable, so the clean worktree sweep can remove them.";

    internal static ServiceName ServiceId { get; } = ServiceName.From("board-pr-sweep");

    /// <summary>Runs without a profile entry, every five minutes.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(5)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var released = await Release(run, cancellationToken).ConfigureAwait(false);
        if (released.IsError)
        {
            return released.Error;
        }

        // why: after the closes. When a worktree's PR closed and its branch already has another open one, the binding is the later event, so the worktree ends up live
        var changed = await worktrees.Run(run, cancellationToken).ConfigureAwait(false);
        if (changed.IsError)
        {
            return changed.Error;
        }

        return changed.Value.Words() is { } words ? new ScheduledResult(Idle: false, released.Value.Idle ? "ok: " + words : $"{released.Value.Summary}, {words}") : released;
    }

    private async ValueTask<Result<ScheduledResult>> Release(ScheduledRun run, CancellationToken cancellationToken)
    {
        var tracked = await views.Where<WorktreeRow>(ViewNames.Worktrees, ViewColumn.Reclaimable, "0", cancellationToken).ConfigureAwait(false);
        if (tracked.IsError)
        {
            return tracked.Error;
        }

        if (!tracked.Value.Any(static w => w.PrimaryPr is not null))
        {
            return ScheduledResult.Quiet;
        }

        string[] bound = [.. tracked.Value.Select(static w => w.PrimaryPr).OfType<string>().Distinct(StringComparer.Ordinal)];
        var closed = await index.Closed(bound, cancellationToken).ConfigureAwait(false);
        if (closed.IsError)
        {
            return closed.Error;
        }

        if (closed.Value is not { } read)
        {
            return ScheduledResult.Quiet;   // no profile, no GitHub source, no full read yet, or its last pull failed: nothing can count as closed
        }

        return await Record([.. read.OrderBy(static p => p.Key, StringComparer.Ordinal)], tracked.Value, run, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ScheduledResult>> Record(KeyValuePair<string, bool>[] closed, IReadOnlyList<WorktreeRow> tracked, ScheduledRun run, CancellationToken cancellationToken)
    {
        var slot = run.Slot.UtcTicks.ToString(CultureInfo.InvariantCulture);
        var released = 0;
        var prs = 0;
        foreach (var (pr, merged) in closed)
        {
            if (BoardPrCloseRules.Decide(pr, merged, headRepo: null, headRef: null, tracked) is not { } payload)
            {
                continue;
            }

            var appended = await ledger.Append(events.Entry(EventTypes.BoardPrClosed, payload, $"{EventTypes.BoardPrClosed}:{pr}:{slot}"), run.Grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                return appended.Error;
            }

            prs++;
            released += payload.Worktrees.Count;
        }

        return released == 0
            ? ScheduledResult.Quiet
            : new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"ok: {prs} closed PR(s), {released} worktree(s) reclaimable"));
    }
}
