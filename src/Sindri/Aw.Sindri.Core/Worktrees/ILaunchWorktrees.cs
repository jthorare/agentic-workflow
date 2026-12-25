using Aw.Kernel;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// Port: the worktrees a launch works in, made through the profile's 'worktrees.strategy' (git_worktree or clove) over <see cref="IWorktrees"/>. A request always names the caller's path and a
/// full 40-hex base commit, never a ref: <see cref="BaseOf"/> turns a ref into one first. The worktree root is resolved on the host only ('$AW_WORKTREE_ROOT', the profile, the default), never
/// from a file in the repo.
/// </summary>
public interface ILaunchWorktrees
{
    /// <summary>The strategy the live profile picks: <see cref="Profile.WorktreeSettings.GitWorktree"/> or <see cref="Profile.WorktreeSettings.Clove"/>.</summary>
    /// <param name="cancellationToken">Cancels the profile read.</param>
    /// <returns>The strategy's name.</returns>
    public ValueTask<string> Strategy(CancellationToken cancellationToken);

    /// <summary>Makes (or finds again) the worktree <paramref name="request"/> names, through the profile's strategy. Idempotent like <see cref="IWorktrees.Create"/>.</summary>
    /// <param name="request">The repo, the 40-hex base, the branch and the caller's path.</param>
    /// <param name="cancellationToken">Cancels the git or clove calls.</param>
    /// <returns>The checkout at the caller's path, or the SND-WT-001..003 error of <see cref="IWorktrees.Create"/>.</returns>
    public ValueTask<Result<WorktreeCheckout>> Ensure(WorktreeRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Re-points the clean worktree at <paramref name="path"/> to <paramref name="branch"/> at <paramref name="baseCommit"/> instead of making a new one ('git switch', hardened like other agent-tree git calls). A branch that exists is
    /// switched to only when its tip is <paramref name="baseCommit"/>; it is never reset. The caller has checked that the tree is clean.
    /// </summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <param name="branch">The branch to check out.</param>
    /// <param name="baseCommit">The full 40-hex commit the branch starts at.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>Success; SND-WT-001 for a bad argument or a strategy that cannot re-point (clove); SND-WT-003 when git refuses (the tree is left as it was).</returns>
    public ValueTask<Result<Unit>> Reuse(string path, string branch, string baseCommit, CancellationToken cancellationToken);

    /// <summary>The full 40-hex commit a ref of the repo points at (a branch, 'origin/main', 'HEAD'). Nothing is fetched.</summary>
    /// <param name="repoRoot">The repo's main checkout, an absolute path.</param>
    /// <param name="reference">The ref; one that starts with '-' is refused.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>The sha; SND-WT-001 for a bad ref; SND-WT-003 when git can't resolve it.</returns>
    public ValueTask<Result<string>> BaseOf(string repoRoot, string reference, CancellationToken cancellationToken);

    /// <summary>Removes the worktree at <paramref name="path"/>, never forced, through the strategy that made it (a clove clone keeps its branch and its forks).</summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <param name="cancellationToken">Cancels the git or clove calls.</param>
    /// <returns>Success; SND-WT-004 when it holds uncommitted, untracked or unpushed work (left as it is); the other errors of <see cref="IWorktrees.Remove(string, CancellationToken)"/>.</returns>
    public ValueTask<Result<Unit>> Remove(string path, CancellationToken cancellationToken);

    /// <summary>Removes the worktree at <paramref name="path"/>, never forced; when <paramref name="allowUnpushed"/> is true (issue 5336), commits already in the merged PR do not block removal.</summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <param name="allowUnpushed">True when HEAD was already verified against the merged PR's head commit.</param>
    /// <param name="cancellationToken">Cancels the git or clove calls.</param>
    /// <returns>Success or the errors of <see cref="Remove(string, CancellationToken)"/>.</returns>
    public ValueTask<Result<Unit>> Remove(string path, bool allowUnpushed, CancellationToken cancellationToken) => Remove(path, cancellationToken);

    /// <summary>The one worktree root of a repo: '$AW_WORKTREE_ROOT' as it is, else '&lt;worktrees.root&gt;/&lt;repo&gt;' from the profile, else '~/repos/aw-wt/&lt;repo&gt;' (skills/_shared/worktree-path.sh).</summary>
    /// <param name="repoRoot">The repo's main checkout, an absolute path.</param>
    /// <param name="cancellationToken">Cancels the profile read.</param>
    /// <returns>The root, an absolute normalized path outside the repo; SND-WT-001 when it would sit inside the repo.</returns>
    public ValueTask<Result<string>> Root(string repoRoot, CancellationToken cancellationToken);

    /// <summary>The profile's wait before the worktree of a failed or stopped run goes (issue 6199).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The wait.</returns>
    public ValueTask<TimeSpan> KeepAfterRun(CancellationToken cancellationToken) => ValueTask.FromResult(Profile.WorktreeSettings.DefaultKeepAfterRun);
}
