using Aw.Kernel;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Core.Graph.Resume;

/// <summary>Reads the live git branch of a tracked worktree before resuming a waiting workflow (issue 5252).</summary>
public interface IWorktreeBranchReader
{
    /// <summary>The branch currently checked out in <paramref name="worktree"/> (falling back to <see cref="WorktreeRow.Branch"/> when no checkout exists on disk, such as a synthetic fixture).</summary>
    /// <param name="worktree">The tracked worktree row.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The live branch name, or null when detached or unreadable.</returns>
    public ValueTask<Result<string?>> CurrentBranch(WorktreeRow worktree, CancellationToken cancellationToken);
}
