using System.Globalization;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Json;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Why the worktree of a workflow run stays (issue 6199). A tree goes when its run ended, nobody works in it and it holds nothing that a remove would lose. A run that did not succeed keeps its
/// tree for the profile's wait. A check that can't be answered keeps the tree.
/// </summary>
/// <param name="views">The workflow runs.</param>
/// <param name="inspector">Reads a tree's branch and ignored files.</param>
/// <param name="agents">Whether an agent works in a tree.</param>
/// <param name="clock">The time.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class EndedRunChecks(IBoardViewReader views, IWorktreeInspector inspector, WorktreeAgents agents, TimeProvider clock)
{
    private const string Succeeded = "succeeded";

    /// <summary>Why one tree stays, read now.</summary>
    /// <param name="found">The tree and the run that made it.</param>
    /// <param name="keep">How long the tree of a run that did not succeed stays.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The reason, or null when nothing speaks for the tree.</returns>
    internal async ValueTask<string?> Stays(CardWorktree found, TimeSpan keep, CancellationToken cancellationToken)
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
