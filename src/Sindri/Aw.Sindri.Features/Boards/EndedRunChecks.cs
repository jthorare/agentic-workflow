using System.Globalization;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Json;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Whether a worktree that a launch made under '.claude/worktrees' may go (issues 6199 and 7651). It goes when the run or the agent it was made for ended, nobody works in it, no open pull request
/// comes from it and it holds nothing that a remove would lose. A run that did not succeed keeps its tree for the profile's wait. A check that can't be answered keeps the tree.
/// </summary>
/// <param name="views">The workflow runs.</param>
/// <param name="inspector">Reads the tree.</param>
/// <param name="agents">Whether an agent works in a tree.</param>
/// <param name="opened">What holds the tree of an agent a person opened.</param>
/// <param name="clock">The time.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class EndedRunChecks(IBoardViewReader views, IWorktreeInspector inspector, WorktreeAgents agents, OpenedTreeChecks opened, TimeProvider clock)
{
    private const string Succeeded = "succeeded";

    /// <summary>Judges one tree, read now.</summary>
    /// <param name="found">The tree and who made it.</param>
    /// <param name="facts">What the pass read before its first tree.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Why it stays, and whether its build output may go all the same.</returns>
    internal async ValueTask<TreeVerdict> Judge(CardWorktree found, LocalTreeFacts facts, CancellationToken cancellationToken)
    {
        if (Unjudged(found) is { } unknown)
        {
            return TreeVerdict.Untouched(unknown);
        }

        var path = found.Tree.Path;
        var merged = await inspector.HeadCommit(path, cancellationToken).ConfigureAwait(false) is { } head && facts.MergedHeads.Contains(head) ? head : null;
        var (reason, over) = await MakerHolds(found, merged is not null, facts, cancellationToken).ConfigureAwait(false);
        var used = over ? await InUse(found, facts, cancellationToken).ConfigureAwait(false) : reason;
        if (used is not null)
        {
            return TreeVerdict.Untouched(used);
        }

        reason ??= await Lost(found, merged, cancellationToken).ConfigureAwait(false);

        // why the look for people comes last: nothing is between it and the remove's own checks
        return await Occupied(path, cancellationToken).ConfigureAwait(false) is { } busy
            ? TreeVerdict.Untouched(busy)
            : new TreeVerdict(reason, merged, Finished: true);
    }

    private string? Unjudged(CardWorktree found) =>
        !inspector.SeesHolders ? "Sindri can't tell which process works in a folder on this system"
            : found.Unsure || (found.Run is null && found.Launch is null) ? "more than one workflow run may have made it, and it is on no run's branch"
            : null;

    // a tree whose maker is not over always has a reason
    private ValueTask<(string? Reason, bool Over)> MakerHolds(CardWorktree found, bool merged, LocalTreeFacts facts, CancellationToken cancellationToken) =>
        found.Run is { } run ? RunHolds(run.Id, merged ? TimeSpan.Zero : facts.Keep, cancellationToken) : opened.Holds(found, merged, facts, cancellationToken);

    private async ValueTask<string?> Occupied(string path, CancellationToken cancellationToken) =>
        agents.In(path) ?? (await inspector.HeldBy(path, cancellationToken).ConfigureAwait(false) is { } holder ? $"{holder} still works in {path}" : null);

    // what makes the tree somebody's work in progress: not even its build output goes
    private async ValueTask<string?> InUse(CardWorktree found, LocalTreeFacts facts, CancellationToken cancellationToken)
    {
        var path = found.Tree.Path;
        var branch = await inspector.CurrentBranch(path, cancellationToken).ConfigureAwait(false);
        if (found.Run is { } run && (branch is null || !CardRunWorktrees.IsBranchOf(run.Id, branch)))
        {
            return $"it is not on the run's branch (now {branch ?? "on none, or git can't say"})";
        }

        if ((await inspector.Inspect(found.Tree, cancellationToken).ConfigureAwait(false)).Dirty)
        {
            return $"it has changes, or git can't say: {await inspector.StatusSummary(path, cancellationToken).ConfigureAwait(false)}";
        }

        return facts.Pulls.Holds(found, branch, await inspector.PublishedAs(path, cancellationToken).ConfigureAwait(false));
    }

    // what a remove would lose
    private async ValueTask<string?> Lost(CardWorktree found, string? merged, CancellationToken cancellationToken) =>
        (merged is null ? await inspector.Unpushed(found.Tree, cancellationToken).ConfigureAwait(false) : null)
            ?? await IgnoredFiles.KeptFor(inspector, found.Tree.Path, cancellationToken).ConfigureAwait(false);

    // the run that made the tree and every run that continues in it, read now: one may have started since the list was made
    private async ValueTask<(string? Reason, bool Over)> RunHolds(WorkflowRunId maker, TimeSpan keep, CancellationToken cancellationToken)
    {
        var runs = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return ($"the workflow runs can't be read: {runs.Error.Message}", false);
        }

        var users = runs.Value.Where(r => r.Id == maker || Continues(r, maker)).ToList();
        if (!users.Exists(r => r.Id == maker))
        {
            return ($"the run {maker.Value} that made it is not known", false);
        }

        if (users.Find(static r => r.EndedAt is null) is { } open)
        {
            return ($"the run {open.Id.Value} that works in it has not ended", false);
        }

        if (users.TrueForAll(static r => string.Equals(r.Status, Succeeded, StringComparison.Ordinal)))
        {
            return (null, true);
        }

        // why: 'open' above left none without an end
        var until = users.Max(static r => r.EndedAt!.Value) + keep;
        var waits = clock.GetUtcNow() < until;
        return (
            waits
                ? string.Create(CultureInfo.InvariantCulture, $"its run did not succeed; kept until {until.ToUniversalTime():yyyy-MM-dd HH:mm} UTC")
                : null,
            true);
    }

    private static bool Continues(WorkflowRunRow run, WorkflowRunId maker) =>
        string.Equals(JsonObjects.TryParse(run.Trigger)?["continue"]?["origin"]?.ToString(), maker.Value, StringComparison.Ordinal);
}
