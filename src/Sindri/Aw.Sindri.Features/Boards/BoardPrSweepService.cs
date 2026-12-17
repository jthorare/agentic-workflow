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
/// source doesn't store) is not known and keeps its worktree; a source that is down closes nothing. Only bound worktrees are released here: a stored PR record doesn't say whether
/// its head is a fork, so the same-repo rule (<see cref="BoardPrCloseRules"/>) has nothing to act on in this pass.
/// The same tick reopens the cards of merged reverts and cancels the runs still in flight on hands-off cards (<see cref="BoardHandsOffSweep"/>).
/// </summary>
/// <param name="views">The tracked worktrees.</param>
/// <param name="index">Which bound PRs a stored record says closed, when the GitHub source can be trusted to say so.</param>
/// <param name="ledger">Records the events.</param>
/// <param name="events">Builds the entries.</param>
/// <param name="reverts">Links the open revert PRs of a card's fix and reopens the card when one merges (issue 5247); runs first on every tick.</param>
/// <param name="handsOff">Cancels the runs still in flight on hands-off cards (boards spec REQ-9); runs second on every tick.</param>
internal sealed class BoardPrSweepService(IViewReader views, IOpenPrIndex index, ILedgerStore ledger, EventFactory events, BoardRevertWatch reverts, BoardHandsOffSweep handsOff) : IScheduledService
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
        var reopened = await reverts.Run(cancellationToken).ConfigureAwait(false);
        if (reopened.IsError)
        {
            return reopened.Error;
        }

        var stopped = await handsOff.Run(cancellationToken).ConfigureAwait(false);
        if (stopped.IsError)
        {
            return stopped.Error;
        }

        var released = await Release(run, cancellationToken).ConfigureAwait(false);
        return released.IsError || !released.Value.Idle || Words(reopened.Value, stopped.Value.Cancelled, stopped.Value.Left) is not { } words ? released : new ScheduledResult(Idle: false, words);
    }

    // what the tick did besides releasing worktrees; null when it did nothing
    private static string? Words(int reopened, int cancelled, int left)
    {
        List<string> parts = [];
        if (reopened > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{reopened} card(s) reopened by a merged revert"));
        }

        if (cancelled > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{cancelled} run(s) of hands-off cards cancelled"));
        }

        if (left > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{left} run(s) of hands-off cards not cancelled yet"));
        }

        return parts.Count == 0 ? null : "ok: " + string.Join(", ", parts);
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
