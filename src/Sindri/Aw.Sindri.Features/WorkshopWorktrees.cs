using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Workshop.Core;

namespace Aw.Sindri.Features;

/// <summary>Finds the checkout a workshop call is about. Only a repo of the profile and its own worktrees count, so no call reads or starts a file from any other folder.</summary>
/// <param name="access">The caller and the profile's repos.</param>
/// <param name="inspector">Lists the worktrees git knows.</param>
/// <param name="registry">The worktrees Sindri made (a clove clone is no git worktree).</param>
/// <param name="files">Resolves links in paths.</param>
internal sealed class WorkshopWorktrees(
    WorktreeAccess access,
    IWorktreeInspector inspector,
    IWorktreeRegistry registry,
    IWorkshopFiles files) : IWorkshopWorktrees
{
    private static readonly HashSet<string> _none = new(StringComparer.Ordinal);

    /// <summary>The checkout.</summary>
    /// <param name="repo">The repo's name; null for the caller's own, or for the one that has <paramref name="worktree"/>.</param>
    /// <param name="worktree">A worktree's absolute path, or a folder in it; null for the repo's main checkout.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The checkout; SND-AUTH-002 for a caller that is neither a person nor a session; SND-CLI-003 when nothing in the profile fits.</returns>
    public async ValueTask<Result<WorkshopTarget>> Find(string? repo, string? worktree, CancellationToken cancellationToken)
    {
        var caller = access.Caller();
        if (caller.IsError)
        {
            return caller.Error;
        }

        IReadOnlyList<(string Name, string Root)> repos;
        if (string.IsNullOrWhiteSpace(worktree) || !string.IsNullOrWhiteSpace(repo))
        {
            var named = await access.Repo(repo, caller.Value, cancellationToken).ConfigureAwait(false);
            if (named.IsError)
            {
                return named.Error;
            }

            repos = [named.Value];
        }
        else
        {
            repos = await access.Repos(cancellationToken).ConfigureAwait(false);
        }

        if (!string.IsNullOrWhiteSpace(worktree))
        {
            return await Holding(repos, worktree, cancellationToken).ConfigureAwait(false);
        }

        var main = files.Normal(repos[0].Root);
        return new WorkshopTarget(repos[0].Name, main, main);
    }

    private async ValueTask<Result<WorkshopTarget>> Holding(IReadOnlyList<(string Name, string Root)> repos, string folder, CancellationToken cancellationToken)
    {
        if (folder[0] != '/')
        {
            return SindriErrors.InvalidInput.With("name the worktree by its absolute path");
        }

        var path = files.Normal(folder);
        WorkshopTarget? best = null;
        foreach (var (name, root) in repos)
        {
            foreach (var tree in await Trees(name, root, cancellationToken).ConfigureAwait(false))
            {
                // why: the longest one wins, because a worktree can lie inside the main checkout
                if (Holds(tree, path) && tree.Length > (best?.Worktree.Length ?? 0) && inspector.HasGit(tree))
                {
                    best = new WorkshopTarget(name, files.Normal(root), tree);
                }
            }
        }

        return best is null ? SindriErrors.InvalidInput.With("that folder is in no worktree of a repo of the profile (sindri worktree list)") : best;
    }

    private async ValueTask<IEnumerable<string>> Trees(string repo, string root, CancellationToken cancellationToken)
    {
        var made = await registry.List(cancellationToken).ConfigureAwait(false);
        var listed = await inspector.Untracked(root, _none, cancellationToken).ConfigureAwait(false);
        return [files.Normal(root), .. made.Where(w => string.Equals(w.Repo, repo, StringComparison.Ordinal)).Select(w => files.Normal(w.Path)), .. listed.Select(w => files.Normal(w.Path))];
    }

    private static bool Holds(string tree, string path) =>
        path.StartsWith(tree, StringComparison.Ordinal) && (path.Length == tree.Length || path[tree.Length] == '/');
}
