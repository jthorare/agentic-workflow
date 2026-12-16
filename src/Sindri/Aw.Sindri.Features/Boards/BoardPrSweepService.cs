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
/// The 'board-pr-sweep' service (D14): every five minutes it looks for tracked worktrees bound to a PR that is no longer open, and records 'board.pr.closed' naming them, so they
/// turn reclaimable and the worktree sweep may remove the clean ones (never forced). A PR counts as closed only when its repo is in 'context.sources.github.repos' and the GitHub
/// source has finished a full read and is usable, so a repo that was never synced, or a source that is down, closes nothing. Only bound worktrees are released here: a stored
/// PR record doesn't say whether its head is a fork, so the same-repo rule (<see cref="BoardPrCloseRules"/>) has nothing to act on in this pass.
/// </summary>
/// <param name="views">The tracked worktrees.</param>
/// <param name="index">The open PRs of the synced repos, when the GitHub source can be trusted to say a PR closed.</param>
/// <param name="ledger">Records the events.</param>
/// <param name="events">Builds the entries.</param>
internal sealed class BoardPrSweepService(IViewReader views, IOpenPrIndex index, ILedgerStore ledger, EventFactory events) : IScheduledService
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
        var tracked = await views.Where<WorktreeRow>(ViewNames.Worktrees, ViewColumn.Reclaimable, "0", cancellationToken).ConfigureAwait(false);
        if (tracked.IsError)
        {
            return tracked.Error;
        }

        if (!tracked.Value.Any(static w => w.PrimaryPr is not null))
        {
            return ScheduledResult.Quiet;
        }

        var open = await index.Read(cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        if (open.Value is not { } read)
        {
            return ScheduledResult.Quiet;   // no profile, no GitHub source, or it hasn't finished a full read: nothing can count as closed
        }

        var closed = tracked.Value.Select(static w => w.PrimaryPr).OfType<string>()
            .Select(static pr => BoardPr.TryParse(pr, out var repo, out var number) ? (Repo: repo, Pr: BoardPr.Format(repo, number)) : (Repo: string.Empty, Pr: string.Empty))
            .Where(p => p.Pr.Length > 0 && read.Repos.Contains(p.Repo) && !read.Open.Contains(p.Pr))
            .Select(static p => p.Pr).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        return await Record(closed, tracked.Value, run, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ScheduledResult>> Record(List<string> closed, IReadOnlyList<WorktreeRow> tracked, ScheduledRun run, CancellationToken cancellationToken)
    {
        var slot = run.Slot.UtcTicks.ToString(CultureInfo.InvariantCulture);
        var released = 0;
        foreach (var pr in closed)
        {
            if (BoardPrCloseRules.Decide(pr, merged: null, headRepo: null, headRef: null, tracked) is not { } payload)
            {
                continue;
            }

            var appended = await ledger.Append(events.Entry(EventTypes.BoardPrClosed, payload, $"{EventTypes.BoardPrClosed}:{pr}:{slot}"), run.Grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                return appended.Error;
            }

            released += payload.Worktrees.Count;
        }

        return released == 0
            ? ScheduledResult.Quiet
            : new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"ok: {closed.Count} closed PR(s), {released} worktree(s) reclaimable"));
    }

}
