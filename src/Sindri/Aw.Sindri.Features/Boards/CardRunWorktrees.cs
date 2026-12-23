using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Json;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The worktrees the workflow runs of a card made (issue 5849). A launch makes one for each agent node at '.claude/worktrees/wf-&lt;slug&gt;-&lt;revision&gt;-&lt;occurrence&gt;-&lt;node&gt;' and records it in no registry,
/// so the folder's name ties it to its run and the run's trigger ties the run to the card. Reads only.
/// </summary>
/// <param name="views">The workflow runs.</param>
/// <param name="repos">The profile's checkouts with their 'owner/name'.</param>
/// <param name="inspector">The trees git lists that nobody tracks.</param>
/// <param name="worktrees">The profile's worktree strategy.</param>
/// <param name="folders">Resolves a tracked tree's real path: git lists real paths.</param>
internal sealed class CardRunWorktrees(IViewReader views, BoardRepos repos, IWorktreeInspector inspector, ILaunchWorktrees worktrees, IRepoScanTree folders)
{
    /// <summary>The start of the folder name of every worktree a run makes: 'wf-&lt;slug&gt;-&lt;revision&gt;-&lt;occurrence&gt;'.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The text; the folder goes on with '-' and the node.</returns>
    internal static string FolderOf(WorkflowRunId run) => "wf-" + run.Value.Replace('@', '-').Replace(':', '-');

    /// <summary>The trees on disk that a run of the card, or a run an event of its PR started, made in a checkout of the PR's repo.</summary>
    /// <param name="card">The card.</param>
    /// <param name="tracked">The worktrees the manager holds; they are left out.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The trees, or the error of the views or the profile.</returns>
    internal async ValueTask<Result<IReadOnlyList<CardWorktree>>> Of(BoardCardRow card, IReadOnlyList<ManagedWorktree> tracked, CancellationToken cancellationToken)
    {
        var listed = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var runs = listed.Value.Where(r => Serves(r, card)).ToList();
        if (runs.Count == 0 || !BoardPr.TryParse(card.PrimaryPr, out var repo, out _))
        {
            return Results.Success<IReadOnlyList<CardWorktree>>([]);
        }

        var checkouts = await repos.Read(cancellationToken).ConfigureAwait(false);
        if (checkouts.IsError)
        {
            return checkouts.Error;
        }

        var paths = tracked.SelectMany(w => new[] { w.Path, folders.Real(w.Path) ?? w.Path }).ToHashSet(StringComparer.Ordinal);
        var found = new List<CardWorktree>();
        foreach (var (checkout, _) in checkouts.Value.Where(c => string.Equals(c.Repo, repo, StringComparison.OrdinalIgnoreCase)))
        {
            found.AddRange(await In(checkout, runs, paths, cancellationToken).ConfigureAwait(false));
        }

        return Results.Success<IReadOnlyList<CardWorktree>>(found);
    }

    private async ValueTask<List<CardWorktree>> In(RepoEntry checkout, List<WorkflowRunRow> runs, HashSet<string> tracked, CancellationToken cancellationToken)
    {
        var strategy = await worktrees.Strategy(cancellationToken).ConfigureAwait(false);
        var found = new List<CardWorktree>();
        foreach (var tree in await inspector.Untracked(checkout.Path, tracked, cancellationToken).ConfigureAwait(false))
        {
            if (inspector.FolderExists(tree.Path) && runs.Find(r => Made(r.Id, tree.Path)) is { } run)
            {
                var record = new ManagedWorktree(WorktreeNames.IdOf(tree.Path), checkout.Name, checkout.Path, tree.Branch, tree.Path, "workflow:" + run.Id.Value, BaseCommit: string.Empty, strategy, run.StartedAt);
                found.Add(new CardWorktree(record, run));
            }
        }

        return found;
    }

    private static bool Serves(WorkflowRunRow run, BoardCardRow card) =>
        CardBoundRun.CardOf(run.Trigger) is { } bound
            ? bound == card.Id
            : JsonObjects.TryParse(run.Trigger) is { } trigger && BoardSettleTrigger.SamePull(trigger, card.PrimaryPr);

    private static bool Made(WorkflowRunId run, string path) => path[(path.LastIndexOf('/') + 1)..].StartsWith(FolderOf(run) + "-", StringComparison.Ordinal);
}
