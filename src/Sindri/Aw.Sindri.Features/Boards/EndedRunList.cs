using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>The worktrees on disk that launches made and nobody tracks: the steps of workflow runs (issue 6199) and the agents opened on cards (issue 7651). Reads only.</summary>
/// <param name="views">The workflow runs.</param>
/// <param name="repos">The profile's checkouts.</param>
/// <param name="runTrees">The trees the runs made.</param>
/// <param name="registry">The worktrees the manager holds; they are the sweep's.</param>
/// <param name="folders">Resolves a tracked tree's real path.</param>
/// <param name="inspector">The trees git lists.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class EndedRunList(
    IBoardViewReader views, BoardRepos repos, CardRunWorktrees runTrees, IWorktreeRegistry registry, IRepoScanTree folders, IWorktreeInspector inspector)
{
    /// <summary>The trees of the profile's checkouts.</summary>
    /// <param name="only">One repo's name, or null for every checkout.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The trees; the error of a read without which no tree can be named.</returns>
    internal async ValueTask<Result<IReadOnlyList<CardWorktree>>> Read(string? only, CancellationToken cancellationToken)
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
        foreach (var (checkout, slug) in checkouts.Value.Where(c => only is null || string.Equals(c.Checkout.Name, only, StringComparison.Ordinal)))
        {
            var trees = await inspector.Untracked(checkout.Path, paths, cancellationToken).ConfigureAwait(false);
            var made = await runTrees.Among(trees, checkout, runs.Value, all, cancellationToken).ConfigureAwait(false);
            made.AddRange(OpenedAmong(trees, checkout));
            found.AddRange(made.Select(t => t with { Slug = slug }));
        }

        return Results.Success<IReadOnlyList<CardWorktree>>([.. found.DistinctBy(static t => t.Tree.Path, StringComparer.Ordinal)]);
    }

    private List<CardWorktree> OpenedAmong(IReadOnlyList<UntrackedWorktree> trees, RepoEntry checkout)
    {
        var root = checkout.Path.TrimEnd('/') + "/.claude/worktrees";
        var found = new List<CardWorktree>();
        foreach (var tree in trees)
        {
            var name = tree.Path[(tree.Path.LastIndexOf('/') + 1)..];
            if (name.StartsWith(CardBranches.Opened, StringComparison.Ordinal) && LaunchId.TryFrom(name[CardBranches.Opened.Length..], out var launch)
                && inspector.FolderExists(tree.Path) && inspector.IsContained(root, tree.Path))
            {
                // why git's own strategy: an open's tree is removed by path, and only 'clove' makes the inspector skip its count of unpushed commits
                var record = new ManagedWorktree(
                    WorktreeNames.IdOf(tree.Path), checkout.Name, checkout.Path, tree.Branch, tree.Path, "launch:" + launch.Value, BaseCommit: string.Empty,
                    WorktreeSettings.GitWorktree, DateTimeOffset.UnixEpoch);
                found.Add(new CardWorktree(record, Run: null) { Launch = launch });
            }
        }

        return found;
    }
}
