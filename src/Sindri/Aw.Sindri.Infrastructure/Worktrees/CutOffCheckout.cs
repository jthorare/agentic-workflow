using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Clears away what a 'git worktree add' that was ended part-way made: the tree, which git keeps locked as 'initializing' until its files are written, and the branch it created. This is the one place that forces a remove:
/// the caller saw the path and the branch free just before its own add, and nobody was told about the tree.
/// </summary>
internal static class CutOffCheckout
{
    /// <summary>Removes the half-made tree and, when the add created it and it has no commit of its own, the branch. Git must have ended.</summary>
    /// <param name="request">The request that was cut off.</param>
    /// <param name="branchIsNew">Whether the add created the branch; one that was there before stays.</param>
    /// <returns>Null when nothing is left, or SND-WT-003 that names what is.</returns>
    internal static async Task<Error?> Clear(WorktreeRequest request, bool branchIsNew) =>
        await ClearTree(request).ConfigureAwait(false) ?? (branchIsNew ? await ClearBranch(request).ConfigureAwait(false) : null);

    private static async Task<Error?> ClearTree(WorktreeRequest request)
    {
        var listed = await GitProcess.Run(request.RepoRoot, ["worktree", "list", "--porcelain"], CancellationToken.None).ConfigureAwait(false);
        if (listed.Exit != 0)
        {
            return Left(request, GitWorktrees.Reason(listed));
        }

        var path = GitWorktrees.Normal(request.Path);
        if (ListedWorktree.Parse(listed.Output).FirstOrDefault(w => GitWorktrees.Normal(w.Path) == path) is not { } tree)
        {
            return null;
        }

        if (!IsOfTheAdd(tree, request))
        {
            return Left(request, "it is in use");
        }

        var removed = await GitProcess.Run(request.RepoRoot, ["worktree", "remove", "--force", "--force", request.Path], CancellationToken.None, budget: Timeout.InfiniteTimeSpan).ConfigureAwait(false);   // twice: once for the files, once for the lock
        return removed.Exit == 0 ? null : Left(request, GitWorktrees.Reason(removed));
    }

    // why: unlocked, git had written all files and ran the post-checkout hook; then only a tree that still is what the add made may go
    private static bool IsOfTheAdd(ListedWorktree tree, WorktreeRequest request) =>
        tree.Locked == "initializing" || (tree.Branch == Ref(request) && tree.Head == request.BaseCommit);

    private static async Task<Error?> ClearBranch(WorktreeRequest request)
    {
        var tip = await GitProcess.Run(request.RepoRoot, ["rev-parse", "--verify", "--quiet", Ref(request)], CancellationToken.None).ConfigureAwait(false);
        if (tip.Exit is not (0 or 1))
        {
            return Left(request, GitWorktrees.Reason(tip));
        }

        if (tip.Output != request.BaseCommit)
        {
            return null;   // never made, or it has a commit of its own
        }

        var deleted = await GitProcess.Run(request.RepoRoot, ["update-ref", "-d", Ref(request), request.BaseCommit], CancellationToken.None).ConfigureAwait(false);   // git deletes it only while it is still at the base
        return deleted.Exit == 0 ? null : Left(request, GitWorktrees.Reason(deleted));
    }

    private static string Ref(WorktreeRequest request) => "refs/heads/" + request.Branch;

    private static Error Left(WorktreeRequest request, string reason) =>
        SindriErrors.WorktreeGitFailed.With($"the checkout was cut off and what it made could not all be removed (look at {request.Path} and the branch {request.Branch}): {reason}");
}
