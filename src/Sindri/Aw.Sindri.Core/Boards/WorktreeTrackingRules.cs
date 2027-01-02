using Aw.Sindri.Core.CardContracts;
namespace Aw.Sindri.Core.Boards;

/// <summary>
/// How 'view_worktrees' follows the registry of worktrees and the open PRs (issue 5328). A worktree's id comes from its path, so a tree removed and made again at the same path has
/// the same id; the time the registry says it was made tells the two apart.
/// </summary>
public static class WorktreeTrackingRules
{
    /// <summary>Whether a registered worktree still needs its 'worktree.tracked': the views hold no row of it, or only the row of an earlier tree at the same path.</summary>
    /// <param name="madeAt">When the registry says the tree was made; its event is always recorded after that.</param>
    /// <param name="row">The views' row with the worktree's id, or null.</param>
    /// <returns>True when the event is missing.</returns>
    public static bool NeedsTracking(DateTimeOffset madeAt, WorktreeRow? row) => row is null || row.CreatedAt < madeAt;

    /// <summary>
    /// The rows whose worktree the registry no longer has. A registry that can't be read names none: that must not drop every row. One that holds nothing names them all.
    /// </summary>
    /// <param name="rows">The views' rows.</param>
    /// <param name="registered">The ids the registry has, or null when it can't be read.</param>
    /// <returns>The rows to release.</returns>
    public static IReadOnlyList<WorktreeRow> Gone(IReadOnlyList<WorktreeRow> rows, IReadOnlySet<string>? registered)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return registered is null ? [] : [.. rows.Where(r => !registered.Contains(r.Id.Value))];
    }

    /// <summary>
    /// The PR to bind a worktree to now, or null to leave it. The PR must be open, in the worktree's repo, and come from the worktree's branch in that same repo: a fork's PR with the
    /// same branch name never binds, and neither does one whose head repo is unknown. A worktree keeps its PR while that PR is open. Once it isn't, another open PR of the branch takes
    /// over (the highest number when there are several), and a reclaimable worktree whose own PR is open again is bound to it again. Both make it live work (<see cref="BoardsProjection"/>).
    /// </summary>
    /// <param name="row">The tracked worktree.</param>
    /// <param name="open">The open PRs.</param>
    /// <returns>'owner/name#42', or null when nothing changes.</returns>
    public static string? PrFor(WorktreeRow row, IReadOnlyList<OpenPrHead> open)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(open);
        if (row.PrimaryPr is { } bound && open.Any(p => string.Equals(BoardPr.Format(p.Repo, p.Number), bound, StringComparison.OrdinalIgnoreCase)))
        {
            return row.Reclaimable ? bound : null;
        }

        return open.Where(p => IsBranchHead(p.Repo, p.HeadRepo, p.HeadRef, row.Repo, row.Branch))
            .OrderByDescending(static p => p.Number).Select(static p => BoardPr.Format(p.Repo, p.Number)).FirstOrDefault();
    }

    /// <summary>Whether a PR's head is <paramref name="branch"/> in <paramref name="repo"/> itself: a fork's PR with the same branch name is not, nor is one whose head repo is unknown.</summary>
    /// <param name="prRepo">The repo the PR is in.</param>
    /// <param name="headRepo">The repo its head branch is in, or null when unknown.</param>
    /// <param name="headRef">The head branch, or null when unknown.</param>
    /// <param name="repo">The repo of the branch.</param>
    /// <param name="branch">The branch.</param>
    /// <returns>True when it is.</returns>
    public static bool IsBranchHead(string prRepo, string? headRepo, string? headRef, string repo, string branch) =>
        Same(prRepo, repo) && headRepo is not null && Same(headRepo, repo) && string.Equals(headRef, branch, StringComparison.Ordinal);

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
