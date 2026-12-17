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
}
