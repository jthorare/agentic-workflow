using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Clears away what a 'git worktree add' that was ended part-way made: the tree, which git keeps locked as 'initializing' until its files are written, and the branch it created. It forces the remove
/// of a locked tree on the add's branch (or, for a detached add, at its commit) only: nobody can have been told about it. A tree whose files are all written (its post-checkout hook still ran) goes only when it has no change, no operation under way, no file that git does not know and no ignored file outside build folders (<see cref="IgnoredFiles"/>).
/// One that stays for such a reason is locked with it, so that <see cref="HalfMadeWorktree"/> refuses it; its <see cref="UnfinishedMark"/> goes only then, or when nothing is left.
/// </summary>
internal static class CutOffCheckout
{
    private const string Initializing = "initializing";   // git's own lock reason while a 'worktree add' writes the files

    /// <summary>Removes the half-made tree and, when the add created it and it has no commit of its own, the branch. Git must have ended.</summary>
    /// <param name="request">The request that was cut off.</param>
    /// <param name="branchIsNew">Whether the add created the branch; one that was there before stays.</param>
    /// <returns>Null when nothing is left, or SND-WT-003 that names what is.</returns>
    internal static async Task<Error?> Clear(WorktreeRequest request, bool branchIsNew) =>
        await ClearTree(new Added(request.RepoRoot, request.Path, "refs/heads/" + request.Branch, request.BaseCommit)).ConfigureAwait(false)
            ?? (branchIsNew ? await ClearBranch(request).ConfigureAwait(false) : null);

    /// <summary>The same for a detached add. Git must have ended.</summary>
    /// <param name="repoRoot">The repo the add ran in.</param>
    /// <param name="path">The tree's folder.</param>
    /// <param name="commit">The full sha the add checked out.</param>
    /// <returns>Null when nothing is left, or SND-WT-003 that names what is.</returns>
    internal static Task<Error?> ClearDetached(string repoRoot, string path, string commit) => ClearTree(new Added(repoRoot, path, Ref: null, commit));

    private static async Task<Error?> ClearTree(Added added)
    {
        var listed = await GitProcess.Run(added.Repo, ["worktree", "list", "--porcelain"], CancellationToken.None).ConfigureAwait(false);
        if (listed.Exit != 0)
        {
            return Left(added, GitWorktrees.Reason(listed));
        }

        var path = GitWorktrees.Normal(added.Path);
        if (GitWorktrees.Parse(listed.Output).FirstOrDefault(w => GitWorktrees.Normal(w.Path) == path) is not { } tree)
        {
            if (Directory.Exists(added.Path))
            {
                return Left(added, "the folder is there, but git does not list it as a worktree");
            }

            await UnfinishedMark.Clear(added.Repo, added.Path).ConfigureAwait(false);
            return null;
        }

        if (!IsOfTheAdd(tree, added))
        {
            return Left(added, "it is in use");
        }

        var halfWritten = tree.Locked == Initializing;
        if (await RemoveTree(added, halfWritten).ConfigureAwait(false) is not { } reason)
        {
            await UnfinishedMark.Clear(added.Repo, added.Path).ConfigureAwait(false);
            return null;
        }

        return Left(added, halfWritten ? reason : await Keep(added, reason).ConfigureAwait(false));
    }

    /// <summary>Locks the tree that stays with its reason; a half-written one has git's own lock. Returns what to report.</summary>
    private static async Task<string> Keep(Added added, string reason)
    {
        var locked = await GitProcess.Run(added.Repo, ["worktree", "lock", "--reason", HalfMadeWorktree.Kept + reason, added.Path], CancellationToken.None).ConfigureAwait(false);
        if (locked.Exit != 0)
        {
            return $"{reason}; git would not lock it ({GitWorktrees.Reason(locked)}), so Sindri's own note refuses it until it is removed";
        }

        await UnfinishedMark.Clear(added.Repo, added.Path).ConfigureAwait(false);
        return reason;
    }

    /// <summary>Removes the tree, or says why it stays.</summary>
    private static async Task<string?> RemoveTree(Added added, bool halfWritten)
    {
        if (!halfWritten && await Unseen(added.Path).ConfigureAwait(false) is { } unseen)
        {
            return unseen;
        }

        string[] force = halfWritten ? ["--force", "--force"] : [];   // twice: once for the files, once for the lock
        var removed = await GitProcess.Run(added.Repo, ["-c", "status.showUntrackedFiles=all", "worktree", "remove", .. force, added.Path], CancellationToken.None, budget: Timeout.InfiniteTimeSpan).ConfigureAwait(false);
        return removed.Exit == 0 ? null : GitWorktrees.Reason(removed);
    }

    // what the plain remove does not see, and would delete
    private static async ValueTask<string?> Unseen(string path) =>
        await WorktreeUnfinished.Why(path, CancellationToken.None).ConfigureAwait(false) is { } unfinished
            ? unfinished.Message
            : await IgnoredFiles.KeptFor(new GitWorktreeInspector(), path, CancellationToken.None).ConfigureAwait(false);

    // why: a second Sindri or a person can make a tree at the same path in the same moment. Half written, it is the add's on its branch (detached: at its commit), or before git wrote a HEAD (all zeros);
    // unlocked, git had written all files and ran the post-checkout hook, and then only a tree that still is what the add made may go
    private static bool IsOfTheAdd(GitWorktrees.Listed tree, Added added)
    {
        var same = string.Equals(tree.Branch, added.Ref, StringComparison.Ordinal);
        var atCommit = tree.Head == added.Commit;
        return tree.Locked == Initializing
            ? (same && (added.Ref is not null || atCommit)) || tree.Head.All(static c => c == '0')
            : same && atCommit;
    }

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

    private static Error Left(WorktreeRequest request, string reason) => Left(new Added(request.RepoRoot, request.Path, Ref(request), request.BaseCommit), reason);

    private static Error Left(Added added, string reason)
    {
        var branch = added.Ref is { } name ? " and the branch " + name["refs/heads/".Length..] : string.Empty;
        return SindriErrors.WorktreeGitFailed.With($"the checkout was cut off and what it made could not all be removed (look at {added.Path}{branch}): {reason}");
    }

    /// <summary>What an add was asked to make; <paramref name="Ref"/> is null for a detached one.</summary>
    private sealed record Added(string Repo, string Path, string? Ref, string Commit);
}
