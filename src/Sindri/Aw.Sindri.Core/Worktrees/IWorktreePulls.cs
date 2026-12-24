namespace Aw.Sindri.Core.Worktrees;

/// <summary>Port: the state of the pull request of each worktree's branch, from what Sindri already stores about pull requests (issue 5042). It never calls the forge.</summary>
public interface IWorktreePulls
{
    /// <summary>Reads the PR state of each of <paramref name="worktrees"/> that has one.</summary>
    /// <param name="worktrees">The worktrees of the list.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>
    /// The state in words ('open', 'draft', 'merged', 'closed') by worktree path. A worktree with no known PR is not in the answer, and a source that fails leaves its worktrees
    /// out: the answer is never an error.
    /// </returns>
    public ValueTask<IReadOnlyDictionary<string, string>> States(IReadOnlyList<WorktreeView> worktrees, CancellationToken cancellationToken);

    /// <summary>
    /// The head commit sha (40 hex digits) of the merged PR each worktree is bound to, from stored PR records (issue 5336). A worktree whose bound PR is not recorded as merged,
    /// whose stored record has no head sha, or whose tracked row names another branch is not in the answer; a source that fails or is untrusted answers empty, never an error.
    /// </summary>
    /// <param name="worktrees">The tracked worktrees.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The merged PR head commit sha by worktree id (<c language="text">ManagedWorktree.Ref</c>).</returns>
    public ValueTask<IReadOnlyDictionary<string, string>> MergedHeads(IReadOnlyList<ManagedWorktree> worktrees, CancellationToken cancellationToken);
}
