using Aw.Kernel;

namespace Aw.Sindri.Core.Checks;

/// <summary>
/// Reads what a branch changed, measured from the repository and never reported by the builder: the changed files, the added lines and the commits. Nothing in Sindri calls it today; the build and ship gates
/// that read it are gone. A push is scanned through <see cref="IOutgoingCommits"/> instead.
/// </summary>
public interface IBranchChanges
{
    /// <summary>The changes in <paramref name="worktree"/> from <paramref name="baseSha"/> to <paramref name="head"/>.</summary>
    /// <param name="worktree">A checkout of the repository.</param>
    /// <param name="baseSha">The commit the branch builds on.</param>
    /// <param name="head">The branch's head.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The changes; an error when a commit is unknown or the repository cannot be read.</returns>
    public ValueTask<Result<BranchChanges>> Between(string worktree, string baseSha, string head, CancellationToken cancellationToken);
}
