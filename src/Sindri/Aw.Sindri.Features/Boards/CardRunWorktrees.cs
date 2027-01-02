using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Connections.Polling;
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
/// so its branch and its folder's name tie it to its run and the run's trigger ties the run to the card. Reads only.
/// </summary>
/// <param name="views">The workflow runs.</param>
/// <param name="repos">The profile's checkouts with their 'owner/name'.</param>
/// <param name="inspector">The trees git lists that nobody tracks.</param>
/// <param name="worktrees">The profile's worktree strategy.</param>
/// <param name="folders">Resolves a tracked tree's real path: git lists real paths.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardRunWorktrees(IBoardViewReader views, BoardRepos repos,
    IWorktreeInspector inspector, ILaunchWorktrees worktrees, IRepoScanTree folders)
{
    /// <summary>The start of the folder name of every worktree a run makes: 'wf-&lt;slug&gt;-&lt;revision&gt;-&lt;occurrence&gt;'.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The text; the folder goes on with '-' and the node.</returns>
    internal static string FolderOf(WorkflowRunId run) => "wf-" + run.Value.Replace('@', '-').Replace(':', '-');

    /// <summary>Whether a run's launch made a branch: they are all under 'wf/&lt;slug&gt;/&lt;revision&gt;-&lt;occurrence&gt;-', and a slug holds no '/', so no other run's branch fits.</summary>
    /// <param name="run">The run.</param>
    /// <param name="branch">The branch, empty for a detached HEAD.</param>
    /// <returns>True when it did.</returns>
    internal static bool IsBranchOf(WorkflowRunId run, string branch) =>
        branch.StartsWith("wf/" + run.Value.Replace('@', '/').Replace(':', '-') + "-", StringComparison.Ordinal);

    /// <summary>The trees on disk that a run of the card, or a run an event of its PR started, made in a checkout of the PR's repo.</summary>
    /// <param name="card">The card.</param>
    /// <param name="settling">The run that settles the card: it goes on, so its own trees are left out.</param>
    /// <param name="tracked">The worktrees the manager holds; they are left out.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The trees, or the error of the views or the profile.</returns>
    internal async ValueTask<Result<IReadOnlyList<CardWorktree>>> Of(BoardCardRow card, WorkflowRunId settling, IReadOnlyList<ManagedWorktree> tracked, CancellationToken cancellationToken)
    {
        var runs = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var own = runs.Value.Where(r => r.Id != settling && Serves(r, card)).Select(static r => r.Id).ToHashSet();
        if (own.Count == 0 || !BoardPr.TryParse(card.PrimaryPr, out var repo, out _))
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
            found.AddRange(await In(checkout, runs.Value, own, paths, cancellationToken).ConfigureAwait(false));
        }

        return Results.Success<IReadOnlyList<CardWorktree>>(found);
    }

    /// <summary>The trees of one checkout that the runs of <paramref name="own"/> made.</summary>
    /// <param name="checkout">The checkout.</param>
    /// <param name="runs">Every workflow run: a folder can fit more than one.</param>
    /// <param name="own">The runs whose trees are wanted.</param>
    /// <param name="tracked">The paths of the worktrees the manager holds; they are left out.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The trees.</returns>
    internal async ValueTask<List<CardWorktree>> In(
        RepoEntry checkout, IReadOnlyList<WorkflowRunRow> runs, HashSet<WorkflowRunId> own, HashSet<string> tracked, CancellationToken cancellationToken)
    {
        var trees = await inspector.Untracked(checkout.Path, tracked, cancellationToken).ConfigureAwait(false);
        return await Among(trees, checkout, runs, own, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The ones of <paramref name="trees"/> that the runs of <paramref name="own"/> made.</summary>
    /// <param name="trees">The checkout's trees that nobody tracks.</param>
    /// <param name="checkout">The checkout.</param>
    /// <param name="runs">Every workflow run: a folder can fit more than one.</param>
    /// <param name="own">The runs whose trees are wanted.</param>
    /// <param name="cancellationToken">Cancels the read of the strategy.</param>
    /// <returns>The trees.</returns>
    internal async ValueTask<List<CardWorktree>> Among(
        IReadOnlyList<UntrackedWorktree> trees, RepoEntry checkout, IReadOnlyList<WorkflowRunRow> runs,
        HashSet<WorkflowRunId> own, CancellationToken cancellationToken)
    {
        var strategy = await worktrees.Strategy(cancellationToken).ConfigureAwait(false);
        var root = checkout.Path.TrimEnd('/') + "/.claude/worktrees";
        var found = new List<CardWorktree>();

        // why IsContained: launches make their trees right under this folder; a link in it to a folder elsewhere, or a tree somebody made elsewhere, is not one of them
        foreach (var tree in trees.Where(t => inspector.FolderExists(t.Path) && inspector.IsContained(root, t.Path)))
        {
            var makers = Makers(runs, tree);
            if (makers.Find(r => own.Contains(r.Id)) is { } run)
            {
                var record = new ManagedWorktree(WorktreeNames.IdOf(tree.Path), checkout.Name, checkout.Path, tree.Branch, tree.Path, "workflow:" + run.Id.Value, BaseCommit: string.Empty, strategy, run.StartedAt);
                found.Add(new CardWorktree(record, run) { Unsure = makers.Count > 1 });
            }
        }

        return found;
    }

    // why every run and not only the card's: 'wf-fix-2-1-7-build' fits run 7 of 'fix-2' and run 1 of 'fix' at revision 2; the branch tells which, and without it nobody can
    private static List<WorkflowRunRow> Makers(IReadOnlyList<WorkflowRunRow> runs, UntrackedWorktree tree)
    {
        var folder = tree.Path[(tree.Path.LastIndexOf('/') + 1)..];
        var fits = runs.Where(r => folder.StartsWith(FolderOf(r.Id) + "-", StringComparison.Ordinal)).ToList();
        return fits.Find(r => IsBranchOf(r.Id, tree.Branch)) is { } exact ? [exact] : fits;
    }

    private static bool Serves(WorkflowRunRow run, BoardCardRow card) =>
        CardBoundRun.CardOf(run.Trigger) is { } bound
            ? bound == card.Id
            : JsonObjects.TryParse(run.Trigger) is { } trigger && BoardSettleTrigger.SamePull(trigger, card.PrimaryPr);
}
