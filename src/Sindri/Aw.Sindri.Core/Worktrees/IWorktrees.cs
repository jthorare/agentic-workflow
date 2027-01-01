using Aw.Kernel;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// Git worktrees for the engine (port; engine spec §6.5 per-run worktrees, 'step.phase.seed' phase worktrees). It never
/// fetches and never resets: a checkout that is not exactly what was asked for is an error, and a dirty
/// tree is never discarded. It forces one remove only: the half-written tree of a <see cref="Create"/> that was cancelled.
/// </summary>
public interface IWorktrees
{
    /// <summary>
    /// Creates the worktree on <see cref="WorktreeRequest.Branch"/> at <see cref="WorktreeRequest.BaseCommit"/>. Idempotent: the
    /// same path and branch with the checkout still at the same base returns the existing checkout. Commits made in it, a detached HEAD or another branch since are SND-WT-002.
    /// A call that is cancelled while git writes the tree removes the tree and the branch it made. The branch stays when it was there before, has a commit of its own or is checked out in another worktree.
    /// </summary>
    /// <param name="request">The repo, base, branch and path.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>
    /// The checkout; SND-WT-001 for a request that is not valid; SND-WT-002 when the path or the branch is already in use at a
    /// different base or branch (nothing is reset); SND-WT-003 when git fails (the repo or the commit is missing), or when a cancelled call could not remove all that it made.
    /// </returns>
    public ValueTask<Result<WorktreeCheckout>> Create(WorktreeRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Resolves a branch of the repo to the commit it points at, so a stacked phase can start at its parent phase's head (line spec §8.3). It never fetches:
    /// the local branch is looked up first, then the same name on 'origin'.
    /// </summary>
    /// <param name="repoRoot">The repo's main checkout, an absolute path.</param>
    /// <param name="branch">The branch name, without 'refs/heads/'.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>The full 40-character commit sha; SND-WT-001 for a repo root that is not absolute or a branch name that is empty or starts with '-'; SND-WT-003 when git fails or the branch is not known here.</returns>
    public ValueTask<Result<string>> Resolve(string repoRoot, string branch, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the worktree at <paramref name="path"/> ('git worktree remove', never with force). Removing a path that
    /// is already gone succeeds, and prunes git's stale entry when the repo is known.
    /// </summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>Success; SND-WT-001 for a relative path; SND-WT-004 when the tree has uncommitted or untracked files, or (a clove clone) commits on no pushed branch (left as it is); SND-WT-003 when git or clove fails.</returns>
    public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the worktree at <paramref name="path"/>, never forced; when <paramref name="allowUnpushed"/> is true (issue 5336: HEAD matched a trusted merged PR's head commit),
    /// skips the adapter's unpushed-commit check while still refusing uncommitted or untracked files.
    /// </summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <param name="allowUnpushed">True when the caller already proved HEAD matches a merged PR's head commit.</param>
    /// <param name="cancellationToken">Cancels the git or clove calls.</param>
    /// <returns>Success or the same errors as <see cref="Remove(string, CancellationToken)"/>.</returns>
    public ValueTask<Result<Unit>> Remove(string path, bool allowUnpushed, CancellationToken cancellationToken) => Remove(path, cancellationToken);
}
