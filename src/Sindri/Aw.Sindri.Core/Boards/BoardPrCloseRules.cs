using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Boards;

/// <summary>
/// Which tracked worktrees a closed PR releases (D14, CSO-M1): the ones bound to the PR; with none bound, and only when the PR's head is a branch of the same repo as its base,
/// the unbound worktrees of that repo on that branch. A fork's PR never releases an unbound worktree, so a stranger's PR from a branch of the same name can't reclaim local work.
/// A worktree already reclaimable is not released again.
/// </summary>
public static class BoardPrCloseRules
{
    /// <summary>The 'board.pr.closed' payload for a closed PR, or null when it releases no worktree.</summary>
    /// <param name="pr">The PR ('owner/name#42').</param>
    /// <param name="merged">Whether it merged, or null when unknown.</param>
    /// <param name="headRepo">The repo (owner/name) of the PR's head branch, or null when unknown (the closed-PR read doesn't give it).</param>
    /// <param name="headRef">The head branch, or null when unknown.</param>
    /// <param name="tracked">The tracked worktrees.</param>
    /// <returns>The payload, or null.</returns>
    public static BoardPrClosed? Decide(string pr, bool? merged, string? headRepo, string? headRef, IReadOnlyList<WorktreeRow> tracked)
    {
        ArgumentNullException.ThrowIfNull(tracked);
        if (!BoardPr.TryParse(pr, out var repo, out var number))
        {
            return null;
        }

        var name = BoardPr.Format(repo, number);
        var live = tracked.Where(static w => !w.Reclaimable).ToList();
        var bound = live.Where(w => string.Equals(w.PrimaryPr, name, StringComparison.OrdinalIgnoreCase)).Select(static w => w.Id).ToList();
        if (bound.Count > 0)
        {
            return new BoardPrClosed(name, merged, BoardPrCloseReason.Binding, bound);
        }

        if (headRepo is null || headRef is null || !string.Equals(headRepo, repo, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var sameRepo = live.Where(w => w.PrimaryPr is null && string.Equals(w.Repo, repo, StringComparison.OrdinalIgnoreCase) && string.Equals(w.Branch, headRef, StringComparison.Ordinal))
            .Select(static w => w.Id).ToList();
        return sameRepo.Count > 0 ? new BoardPrClosed(name, merged, BoardPrCloseReason.SameRepo, sameRepo) : null;
    }
}
