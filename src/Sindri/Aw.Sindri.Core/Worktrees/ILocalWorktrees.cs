using Aw.Kernel;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// Port: the worktrees Sindri's launches made under a repo's '.claude/worktrees', which no registry holds (issue 7651): one for each step of a workflow run and one for each agent opened on a card.
/// The 'board-pr-sweep' service and 'sindri worktree sweep' clean them up by the same checks.
/// </summary>
public interface ILocalWorktrees
{
    /// <summary>Removes the finished trees and deletes the build output of finished trees that stay. A tree with a live session, an open pull request or changes is not touched.</summary>
    /// <param name="repo">One repo's name in the profile, or null for every repo.</param>
    /// <param name="apply">False only says what would go.</param>
    /// <param name="cancellationToken">Cancels the reads and the checks.</param>
    /// <returns>What went and what stayed; the error of a read without which no tree can be judged.</returns>
    public ValueTask<Result<LocalWorktreeSweep>> Sweep(string? repo, bool apply, CancellationToken cancellationToken);
}
