using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Json;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Removes the worktrees of ended workflow runs (issue 6199). A settled card takes its runs' trees with it, but a run of a card with no PR is never settled. A tree goes when its run ended, nobody
/// works in it and it holds nothing that a remove would lose; the branch stays. A run that did not succeed keeps its tree for the profile's wait. A check that can't be answered keeps the tree.
/// Every check is made for one tree right before its remove, never from the list the pass started with. The remove is never forced.
/// </summary>
/// <param name="views">The workflow runs.</param>
/// <param name="repos">The profile's checkouts.</param>
/// <param name="runTrees">The trees the runs made.</param>
/// <param name="registry">The worktrees the manager holds; they are the sweep's.</param>
/// <param name="inspector">Reads a tree's branch and ignored files.</param>
/// <param name="removal">Removes one tree, after its own checks: a process in it, unpushed commits, changes.</param>
/// <param name="agents">Whether an agent works in a tree.</param>
/// <param name="worktrees">The profile's wait.</param>
/// <param name="kept">Where the reasons of this pass go.</param>
/// <param name="folders">Resolves a tracked tree's real path.</param>
/// <param name="clock">The time.</param>
internal sealed class EndedRunTrees(IViewReader views, BoardRepos repos, CardRunWorktrees runTrees, IWorktreeRegistry registry, IWorktreeInspector inspector,
    TrackedWorktreeRemoval removal, WorktreeAgents agents, ILaunchWorktrees worktrees, EndedRunKept kept, IRepoScanTree folders, TimeProvider clock)
{
    private const string Succeeded = "succeeded";

    /// <summary>One pass over every checkout of the profile.</summary>
    /// <param name="cancellationToken">Cancels the reads and the checks.</param>
    /// <returns>How many trees went; the error of a read without which no tree can be named.</returns>
    public async ValueTask<Result<int>> Run(CancellationToken cancellationToken)
    {
        var listed = await List(cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var keep = await worktrees.KeepAfterRun(cancellationToken).ConfigureAwait(false);
        var reasons = new Dictionary<string, string>(StringComparer.Ordinal);
        var removed = 0;
        foreach (var found in listed.Value)
        {
            var reason = await Stays(found, keep, cancellationToken).ConfigureAwait(false);
            if (reason is null)
            {
                var gone = await removal.RemoveUntracked(found.Tree, mergedHead: null, cancellationToken).ConfigureAwait(false);
                reason = gone.IsError ? gone.Error.Message : null;
                removed += gone.IsError ? 0 : 1;
            }

            if (reason is not null)
            {
                reasons[found.Tree.Path] = reason;
            }
        }

        kept.Replace(reasons);
        return removed;
    }

    private async ValueTask<Result<IReadOnlyList<CardWorktree>>> List(CancellationToken cancellationToken)
    {
        var runs = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var checkouts = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (checkouts.IsError)
        {
            return checkouts.Error;
        }

        var tracked = await registry.ReadForWrite(cancellationToken).ConfigureAwait(false);
        if (tracked.IsError)
        {
            return tracked.Error;
        }

        var paths = tracked.Value.SelectMany(w => new[] { w.Path, folders.Real(w.Path) ?? w.Path }).ToHashSet(StringComparer.Ordinal);
        var all = runs.Value.Select(static r => r.Id).ToHashSet();
        var found = new List<CardWorktree>();
        foreach (var (checkout, _) in checkouts.Value)
        {
            found.AddRange(await runTrees.In(checkout, runs.Value, all, paths, cancellationToken).ConfigureAwait(false));
        }

        return Results.Success<IReadOnlyList<CardWorktree>>([.. found.DistinctBy(static t => t.Tree.Path, StringComparer.Ordinal)]);
    }

    // why one tree stays; null when nothing speaks for it
    private async ValueTask<string?> Stays(CardWorktree found, TimeSpan keep, CancellationToken cancellationToken)
    {
        if (!inspector.SeesHolders)
        {
            return "Sindri can't tell which process works in a folder on this system";
        }

        if (found.Unsure || found.Run is not { } maker)
        {
            return "more than one workflow run may have made it, and it is on no run's branch";
        }

        return await RunHolds(maker.Id, keep, cancellationToken).ConfigureAwait(false) ?? await TreeHolds(found.Tree.Path, maker.Id, cancellationToken).ConfigureAwait(false);
    }

    // the run that made the tree and every run that continues in it, read now: one may have started since the list was made
    private async ValueTask<string?> RunHolds(WorkflowRunId maker, TimeSpan keep, CancellationToken cancellationToken)
    {
        var runs = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return $"the workflow runs can't be read: {runs.Error.Message}";
        }

        var users = runs.Value.Where(r => r.Id == maker || Continues(r, maker)).ToList();
        if (!users.Exists(r => r.Id == maker))
        {
            return $"the run {maker.Value} that made it is not known";
        }

        if (users.Find(static r => r.EndedAt is null) is { } open)
        {
            return $"the run {open.Id.Value} that works in it has not ended";
        }

        if (users.TrueForAll(static r => string.Equals(r.Status, Succeeded, StringComparison.Ordinal)))
        {
            return null;
        }

        // why: 'open' above left none without an end
        var until = users.Max(static r => r.EndedAt!.Value) + keep;
        return clock.GetUtcNow() < until ? string.Create(CultureInfo.InvariantCulture, $"its run did not succeed; kept until {until.ToUniversalTime():yyyy-MM-dd HH:mm} UTC") : null;
    }

    // why the agents come last: nothing is between that look and the remove's own checks
    private async ValueTask<string?> TreeHolds(string path, WorkflowRunId maker, CancellationToken cancellationToken)
    {
        var branch = await inspector.CurrentBranch(path, cancellationToken).ConfigureAwait(false);
        if (branch is null || !CardRunWorktrees.IsBranchOf(maker, branch))
        {
            return $"it is not on the run's branch (now {branch ?? "on none, or git can't say"})";
        }

        return await IgnoredFiles.KeptFor(inspector, path, cancellationToken).ConfigureAwait(false) ?? agents.In(path);
    }

    private static bool Continues(WorkflowRunRow run, WorkflowRunId maker) =>
        string.Equals(JsonObjects.TryParse(run.Trigger)?["continue"]?["origin"]?.ToString(), maker.Value, StringComparison.Ordinal);
}
