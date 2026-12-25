using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Clears away what a 'git worktree add' that was ended part-way made: the tree, which git keeps locked as 'initializing' until its files are written, and the branch it created. It forces the remove
/// of a locked tree on the add's branch only: nobody can have been told about it. A tree whose files are all written (its post-checkout hook still ran) goes only when it has no change, no operation under way, no file that git does not know and no ignored file outside build folders (<see cref="IgnoredFiles"/>).
/// </summary>
internal static class CutOffCheckout
{
    private const string Initializing = "initializing";   // git's own lock reason while a 'worktree add' writes the files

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
        if (GitWorktrees.Parse(listed.Output).FirstOrDefault(w => GitWorktrees.Normal(w.Path) == path) is not { } tree)
        {
            return Directory.Exists(request.Path) ? Left(request, "the folder is there, but git does not list it as a worktree") : null;
        }

        return IsOfTheAdd(tree, request) ? await RemoveTree(request, tree.Locked == Initializing).ConfigureAwait(false) : Left(request, "it is in use");
    }

    private static async Task<Error?> RemoveTree(WorktreeRequest request, bool halfWritten)
    {
        if (!halfWritten && await Unseen(request.Path).ConfigureAwait(false) is { } unseen)
        {
            return Left(request, unseen);
        }

        string[] force = halfWritten ? ["--force", "--force"] : [];   // twice: once for the files, once for the lock
        var removed = await GitProcess.Run(request.RepoRoot, ["-c", "status.showUntrackedFiles=all", "worktree", "remove", .. force, request.Path], CancellationToken.None, budget: Timeout.InfiniteTimeSpan).ConfigureAwait(false);
        return removed.Exit == 0 ? null : Left(request, GitWorktrees.Reason(removed));
    }

    // what the plain remove does not see, and would delete
    private static async ValueTask<string?> Unseen(string path) =>
        await WorktreeUnfinished.Why(path, CancellationToken.None).ConfigureAwait(false) is { } unfinished
            ? unfinished.Message
            : await IgnoredFiles.KeptFor(new GitWorktreeInspector(), path, CancellationToken.None).ConfigureAwait(false);

    // why: a second Sindri or a person can make a tree at the same path in the same moment. Half written, it is the add's on its branch, or before git wrote a HEAD (all zeros);
    // unlocked, git had written all files and ran the post-checkout hook, and then only a tree that still is what the add made may go
    private static bool IsOfTheAdd(GitWorktrees.Listed tree, WorktreeRequest request) =>
        tree.Locked == Initializing
            ? tree.Branch == Ref(request) || tree.Head.All(static c => c == '0')
            : tree.Branch == Ref(request) && tree.Head == request.BaseCommit;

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

        var listed = await GitProcess.Run(request.RepoRoot, ["worktree", "list", "--porcelain"], CancellationToken.None).ConfigureAwait(false);
        if (listed.Exit != 0 || GitWorktrees.Parse(listed.Output).Exists(w => w.Branch == Ref(request)))
        {
            return listed.Exit == 0 ? null : Left(request, GitWorktrees.Reason(listed));   // null: somebody checked it out in another worktree
        }

        var deleted = await GitProcess.Run(request.RepoRoot, ["update-ref", "-d", Ref(request), request.BaseCommit], CancellationToken.None).ConfigureAwait(false);   // git deletes it only while it is still at the base
        return deleted.Exit == 0 ? null : Left(request, GitWorktrees.Reason(deleted));
    }

    private static string Ref(WorktreeRequest request) => "refs/heads/" + request.Branch;

    private static Error Left(WorktreeRequest request, string reason) =>
        SindriErrors.WorktreeGitFailed.With($"the checkout was cut off and what it made could not all be removed (look at {request.Path} and the branch {request.Branch}): {reason}");
}
