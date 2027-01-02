using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Core.Graph.Resume;

/// <summary>Reads the live git branch of a tracked worktree before resuming a waiting workflow (issue 5252).</summary>
public interface IWorktreeBranchReader
{
    /// <summary>The live branch currently checked out in <paramref name="worktree"/>; fails closed (returns null) when no checkout or readable HEAD exists on disk.</summary>
    /// <param name="worktree">The tracked worktree row.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The live branch name, or null when detached or unreadable.</returns>
    public ValueTask<Result<string?>> CurrentBranch(WorktreeRow worktree, CancellationToken cancellationToken);
}
