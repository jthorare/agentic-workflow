using Aw.Kernel;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// Port: a commit made on the host for a session whose worktree's '.git' it may not write (a standalone clone's git metadata is read-only in the sandbox). It commits only in the launch's
/// verified worktree, with no system or global git config, no hooks, no fsmonitor, no ssh, no filters, the message on stdin and the paths after '--'; it never amends.
/// </summary>
public interface IHostGitCommit
{
    /// <summary>Commits the named paths of the launch's worktree.</summary>
    /// <param name="request">The verified worktree, the message and the paths.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The new commit's 40-hex sha; SND-WT-001 for a request that is refused (a bad message, path or worktree, or a file whose filter attribute names a driver, 'filter=' included); SND-WT-003 when git fails.</returns>
    public ValueTask<Result<string>> Commit(HostGitCommitRequest request, CancellationToken cancellationToken);
}
