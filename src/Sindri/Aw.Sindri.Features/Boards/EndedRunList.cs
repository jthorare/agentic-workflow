using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>The worktrees on disk that workflow runs made and nobody tracks (issue 6199). Reads only.</summary>
/// <param name="views">The workflow runs.</param>
/// <param name="repos">The profile's checkouts.</param>
/// <param name="runTrees">The trees the runs made.</param>
/// <param name="registry">The worktrees the manager holds; they are the sweep's.</param>
/// <param name="folders">Resolves a tracked tree's real path.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class EndedRunList(IBoardViewReader views, BoardRepos repos, CardRunWorktrees runTrees, IWorktreeRegistry registry, IRepoScanTree folders)
{
    /// <summary>The trees of every checkout of the profile.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The trees; the error of a read without which no tree can be named.</returns>
    internal async ValueTask<Result<IReadOnlyList<CardWorktree>>> Read(CancellationToken cancellationToken)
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
}
