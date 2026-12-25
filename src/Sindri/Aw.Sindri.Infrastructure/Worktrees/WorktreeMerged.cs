using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Whether a tree's work is merged. A commit is merged when it has commits of its own and came into origin/main, origin/master, main or master through a merge commit: it is in that branch and is not on any main branch's
/// first-parent chain. Both the tip of the recorded branch and the checked-out commit (HEAD) must be merged. So a tree still at its base, reset behind it, detached with unmerged commits, switched to an unmerged branch,
/// moved onto a newer commit of main (a fast-forward, 'git pull', a rebase with no work), or whose recorded branch is unmerged or gone, is not merged, whatever main did since.
/// </summary>
internal static class WorktreeMerged
{
    /// <summary>The refs that count as main, the remote ones first.</summary>
    internal static readonly string[] Mains = ["refs/remotes/origin/main", "refs/remotes/origin/master", "refs/heads/main", "refs/heads/master"];

    /// <summary>Whether the tree's recorded branch and its HEAD are both merged.</summary>
    internal static async ValueTask<bool> Of(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        // why the recorded branch: a tree detached at or switched to merged work may still be the only folder of an unmerged branch
        var tip = await CommitOf(worktree.RepoRoot, "refs/heads/" + worktree.Branch, cancellationToken).ConfigureAwait(false);
        if (tip is null || !await IsMerged(worktree, tip, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        // why HEAD in worktree.Path: a tree switched to another branch or detached with commits must be judged by what is checked out, not only by its recorded branch (issue 5027)
        var head = Path.Exists(Path.Combine(worktree.Path, ".git")) ? await CommitOf(worktree.Path, "HEAD", cancellationToken).ConfigureAwait(false) : null;
        return head is not null && (string.Equals(head, tip, StringComparison.Ordinal) || await IsMerged(worktree, head, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The full sha of <paramref name="reference"/> as git reads it in <paramref name="directory"/>, or null when it gives none.</summary>
    internal static async ValueTask<string?> CommitOf(string directory, string reference, CancellationToken cancellationToken)
    {
        var read = await GitProcess.Run(directory, ["rev-parse", "--verify", "--quiet", reference + "^{commit}"], cancellationToken).ConfigureAwait(false);
        var sha = read.Output.Trim();
        return read.Exit == 0 && WorktreeMergedHead.IsFullSha(sha) ? sha : null;
    }

    private static async ValueTask<bool> IsMerged(ManagedWorktree worktree, string sha, CancellationToken cancellationToken)
    {
        if (string.Equals(sha, worktree.BaseCommit, StringComparison.Ordinal))
        {
            return false;
        }

        // A tip the base is not in (the branch was reset behind its base, or moved to another line) is not work on top of the base, however old a commit of main it is.
        var grew = await GitProcess.Run(worktree.RepoRoot, ["merge-base", "--is-ancestor", worktree.BaseCommit, sha], cancellationToken).ConfigureAwait(false);
        return grew.Exit == 0 && await MergedIntoAnyMain(worktree, sha, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<bool> MergedIntoAnyMain(ManagedWorktree worktree, string sha, CancellationToken cancellationToken)
    {
        var merged = false;
        foreach (var main in Mains)
        {
            var inside = await GitProcess.Run(worktree.RepoRoot, ["merge-base", "--is-ancestor", sha, main], cancellationToken).ConfigureAwait(false);
            // why: a git that gave no answer for a main branch is a doubt, and a doubt keeps the tree
            if (inside.Exit < 0 || (inside.Exit == 0 && await OnFirstParentChain(worktree, sha, main, cancellationToken).ConfigureAwait(false)))
            {
                return false;
            }

            merged |= inside.Exit == 0;
        }

        return merged;
    }

    /// <summary>
    /// Whether <paramref name="sha"/> is one of <paramref name="main"/>'s own commits since the worktree's base: a tip there is main itself (the branch was fast-forwarded or rebased onto it), not work
    /// that was merged. A list that can't be read counts as on the chain, so the tree is kept.
    /// </summary>
    private static async ValueTask<bool> OnFirstParentChain(ManagedWorktree worktree, string sha, string main, CancellationToken cancellationToken)
    {
        var chain = await GitProcess.Run(worktree.RepoRoot, ["rev-list", "--first-parent", main, "--not", worktree.BaseCommit], cancellationToken).ConfigureAwait(false);
        return chain.Exit != 0 || chain.Output.Split('\n').Any(line => string.Equals(line.Trim(), sha, StringComparison.Ordinal));
    }
}
