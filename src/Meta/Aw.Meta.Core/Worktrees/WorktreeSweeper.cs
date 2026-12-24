using System.Globalization;
using Aw.Kernel;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Logs;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.Worktrees;

/// <summary>
/// Removes the worktrees the rules allow, one at a time: "git worktree move" puts the tree at "&lt;path&gt;.removing-&lt;pr|sweep&gt;", then
/// "git worktree remove" deletes it there (never forced). A tree "git status --porcelain" lists anything in is kept at its path first (git would refuse it); a refused move leaves the tree whole;
/// a refused remove leaves it at the moved path, never half deleted at the lane's path (#4552). Then it prunes. Each removal is judged again just before it. Branches are never deleted. A sweep that cannot judge anything removes nothing.
/// </summary>
/// <param name="inspector">Judges the worktrees.</param>
/// <param name="repo">The git calls.</param>
/// <param name="log">The running log.</param>
/// <param name="values">Keeps the last sweep's line.</param>
/// <param name="clock">Dates the log line.</param>
public sealed class WorktreeSweeper(WorktreeInspector inspector, RepoCommands repo, IRunningLog log, IKeyValueStore values, TimeProvider clock)
{
    private const int ListedPaths = 3;

    /// <summary>The same sweeps over other gh and git calls (a poll's, bound by its limit and the stop signal): the fetch, the branch and pull request reads, the removal and the prune.</summary>
    /// <param name="github">The calls to use.</param>
    /// <returns>A sweeper over them.</returns>
    public WorktreeSweeper Using(RepoCommands github) => new(inspector.Using(github), github, log, values, clock);

    /// <summary>Sweeps a scope.</summary>
    /// <param name="team">The team config.</param>
    /// <param name="scope">Which worktrees to consider.</param>
    /// <param name="mode">Remove, or only report.</param>
    /// <param name="trigger">Names who asked (sweep, merge-run, watch); goes into the log line.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What was removed and kept, or an error when nothing could be judged.</returns>
    public async ValueTask<Result<SweepOutcome>> Sweep(TeamConfig team, WorktreeScope scope, SweepMode mode, string trigger, CancellationToken cancellationToken)
    {
        var done = await Run(new Job(team, scope, mode, trigger, Record: mode == SweepMode.Remove), cancellationToken).ConfigureAwait(false);
        return done.IsError ? done.Error : done.Value.Outcome;
    }

    /// <summary>The sweep a trigger runs for pull requests that ended: removes (or, with the config's Enabled false, only reports), logs a line and keeps it as the last sweep.</summary>
    /// <param name="team">The team config.</param>
    /// <param name="prs">The pull requests that merged or closed.</param>
    /// <param name="trigger">merge-run or watch.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The one summary line (empty when no worktree belongs to those pull requests), or an error.</returns>
    public async ValueTask<Result<string>> Triggered(TeamConfig team, IReadOnlyCollection<int> prs, string trigger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(prs);
        var mode = team.Worktrees.Enabled ? SweepMode.Remove : SweepMode.DryRun;
        var done = await Run(new Job(team, WorktreeScope.ForPrs(prs), mode, trigger, Record: true), cancellationToken).ConfigureAwait(false);
        return done.IsError ? done.Error : done.Value.Line.Length == 0 ? string.Empty : "WORKTREES" + done.Value.Line["worktrees".Length..];
    }

    private sealed record Job(TeamConfig Team, WorktreeScope Scope, SweepMode Mode, string Trigger, bool Record);

    private async ValueTask<Result<(SweepOutcome Outcome, string Line)>> Run(Job job, CancellationToken cancellationToken)
    {
        var (team, scope, mode, trigger, record) = job;
        ArgumentNullException.ThrowIfNull(team);
        ArgumentNullException.ThrowIfNull(scope);
        var started = clock.GetUtcNow();
        var inspected = await inspector.Inspect(team, scope, fetch: true, onlyPath: null, cancellationToken).ConfigureAwait(false);
        if (inspected.IsError)
        {
            return inspected.Error;
        }

        var outcome = await Apply(team, scope, mode, inspected.Value, cancellationToken).ConfigureAwait(false);
        if (mode == SweepMode.Remove)
        {
            await Mark(scope, inspected.Value, started, cancellationToken).ConfigureAwait(false);
        }

        var line = outcome.Removed.Count + outcome.Kept.Count == 0 ? string.Empty : Summary(trigger, scope, outcome);
        if (record && line.Length > 0)
        {
            _ = await log.Append(LogLine.Event(LogKind.Note, clock.GetUtcNow(), line), cancellationToken).ConfigureAwait(false);
            _ = await values.Set(KvKeys.WorktreesLast, line, cancellationToken).ConfigureAwait(false);
        }

        return (outcome, line);
    }

    // The marker moves only after the removals, which judged again against the previous one; the next sweep keeps whatever changed after this one began.
    private async ValueTask Mark(WorktreeScope scope, IReadOnlyList<WorktreeReport> reports, DateTimeOffset started, CancellationToken cancellationToken)
    {
        // A scoped sweep (--pr, --path, merge-run, watch) never moves the global marker: it would shrink rule 7's window for trees it never looked at.
        // A --path sweep records a marker for the tree it looked at only, so the next run of it has something to compare with (#3350).
        var key = scope.Path is not null
            ? reports.Count == 1 ? KvKeys.WorktreesPathSweepStart(WorktreeRoots.Normalize(reports[0].Path)) : null
            : scope.Prs is null ? KvKeys.WorktreesSweepStart : null;
        if (key is not null)
        {
            _ = await values.Set(key, started.ToString("O", CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<SweepOutcome> Apply(TeamConfig team, WorktreeScope scope, SweepMode mode, IReadOnlyList<WorktreeReport> reports, CancellationToken cancellationToken)
    {
        List<WorktreeReport> removed = [];
        List<WorktreeReport> kept = [];
        foreach (var report in reports)
        {
            var refused = report.Decision != WorktreeDecision.Removable ? report
                : mode == SweepMode.DryRun ? null
                : await Remove(team, scope, report, cancellationToken).ConfigureAwait(false);
            (refused is null ? removed : kept).Add(refused ?? report);
        }

        if (mode == SweepMode.Remove && removed.Count > 0)
        {
            _ = await repo.Git(team.Repo, "worktree", "prune").ConfigureAwait(false);
        }

        return new SweepOutcome(mode == SweepMode.DryRun, removed, kept, kept.Count(static r => r.Reasons.Any(static x => x.StartsWith(RefusedPrefix, StringComparison.Ordinal) || x.StartsWith(MoveRefusedPrefix, StringComparison.Ordinal) || x.StartsWith(WouldRefusePrefix, StringComparison.Ordinal))));
    }

    private const string RefusedPrefix = "git refused to remove it: ";
    private const string MoveRefusedPrefix = "git refused to move it: ";
    private const string WouldRefusePrefix = "git would refuse: ";

    // Null when removed; else the report, now kept, with why. The verdict is taken again first: a process may have started since the inspection.
    private async ValueTask<WorktreeReport?> Remove(TeamConfig team, WorktreeScope scope, WorktreeReport report, CancellationToken cancellationToken)
    {
        var again = await inspector.Inspect(team, scope, fetch: false, report.Path, cancellationToken).ConfigureAwait(false);
        if (again.IsError || again.Value.Count != 1 || again.Value[0].Decision != WorktreeDecision.Removable)
        {
            return report with { Decision = WorktreeDecision.Kept, Reasons = again.IsError ? ["could not check it again before removing: " + again.Error.Message] : again.Value.Count == 1 ? again.Value[0].Reasons : ["it was gone before it could be removed"] };
        }

        // Git's own clean check comes first (it is the one "git worktree remove" makes before it deletes anything): a tree git would refuse stays whole at its path, moved nowhere.
        var dirty = await repo.Git(report.Path, "status", "--porcelain", "--untracked-files=normal").ConfigureAwait(false);
        if (dirty.IsError)
        {
            return report with { Decision = WorktreeDecision.Kept, Reasons = ["could not check it with git status: " + dirty.Error.Message.ReplaceLineEndings(" ")] };
        }

        var changed = dirty.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
        if (changed > 0)
        {
            return report with { Decision = WorktreeDecision.Kept, Reasons = [WouldRefusePrefix + changed.ToString(CultureInfo.InvariantCulture) + " uncommitted or untracked file(s)"] };
        }

        // Then move: git deletes files before it can fail, so a refused in-place remove would leave the lane's path half empty. A refused move changes nothing.
        var (moved, refusedMove) = await MoveAside(team, report).ConfigureAwait(false);
        if (refusedMove is not null)
        {
            return refusedMove;
        }

        var removed = await repo.Git(team.Repo, "-c", "status.showUntrackedFiles=all", "worktree", "remove", moved).ConfigureAwait(false);
        return removed.IsError ? report with { Decision = WorktreeDecision.Kept, Reasons = [RefusedPrefix + removed.Error.Message.ReplaceLineEndings(" ") + " (left at " + moved + ")"] } : null;
    }

    // A leftover of an earlier refused remove already sits at "<path>.removing-<n>": it stays where it is, never moved again (the name would grow each sweep).
    private async ValueTask<(string Moved, WorktreeReport? Refused)> MoveAside(TeamConfig team, WorktreeReport report)
    {
        var name = report.Path[(report.Path.LastIndexOf('/') + 1)..];
        if (name.Contains(".removing-", StringComparison.Ordinal))
        {
            return (report.Path, null);
        }

        var moved = report.Path + ".removing-" + (report.Pr is { } pr ? pr.ToString(CultureInfo.InvariantCulture) : "sweep");
        var move = await repo.Git(team.Repo, "worktree", "move", report.Path, moved).ConfigureAwait(false);
        return move.IsError ? (moved, report with { Decision = WorktreeDecision.Kept, Reasons = [MoveRefusedPrefix + move.Error.Message.ReplaceLineEndings(" ")] }) : (moved, null);
    }

    // "worktrees merge-run #7: removed 2 (/a, /b); kept 1 (/c: reason; reason)".
    private static string Summary(string trigger, WorktreeScope scope, SweepOutcome outcome)
    {
        var prs = scope.Prs is { Count: > 0 } set ? " " + string.Join(',', set.Order().Select(static n => "#" + n.ToString(CultureInfo.InvariantCulture))) : string.Empty;
        var verb = outcome.DryRun ? "would remove" : "removed";
        var removed = $"{verb} {outcome.Removed.Count.ToString(CultureInfo.InvariantCulture)}{Listed(outcome.Removed.Select(static r => r.Path))}";
        var kept = $"kept {outcome.Kept.Count.ToString(CultureInfo.InvariantCulture)}{Listed(outcome.Kept.Select(static r => r.Path + ": " + string.Join("; ", r.Reasons)))}";
        return $"worktrees {trigger}{prs}: {removed}; {kept}";
    }

    private static string Listed(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count == 0 ? string.Empty : " (" + string.Join(", ", list.Take(ListedPaths)) + (list.Count > ListedPaths ? ", ..." : string.Empty) + ")";
    }
}
