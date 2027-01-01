using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>Frees one path for a start whose folder there is gone; every other entry git has stays.</summary>
internal static class GoneEntry
{
    // why: a folder deleted by hand leaves its entry, and 'worktree add' refuses the path. Only that entry goes (a repo-wide prune would take others whose folder is away), and only
    // when git lists it as prunable or locked: another start can have made a tree here since the look at the folder. Git refuses a locked one, and a path it does not list is left to the add
    internal static async ValueTask<Error?> Freed(string repoPath, string worktree, CancellationToken cancellationToken)
    {
        if (await OldEntry(repoPath, worktree, cancellationToken).ConfigureAwait(false) is not { } entry)
        {
            return null;
        }

        if (entry.Prunable && entry.Branch is null && entry.Head.Any(static c => c != '0') && await OnlyName(repoPath, worktree, entry.Head, cancellationToken).ConfigureAwait(false) is { } only)
        {
            return only;
        }

        var removed = await GitProcess.Run(repoPath, ["worktree", "remove", worktree], cancellationToken).ConfigureAwait(false);
        return removed.Exit != 0 && removed.Error.Contains("locked working tree", StringComparison.Ordinal) && !Directory.Exists(worktree)
            ? SindriErrors.LaunchRepoMissing.With(HalfMadeWorktree.Gone(repoPath, worktree, removed.Error.Trim()))
            : null;
    }

    private static async ValueTask<GitWorktrees.Listed?> OldEntry(string repoPath, string worktree, CancellationToken cancellationToken)
    {
        var listed = await GitProcess.Run(repoPath, ["worktree", "list", "--porcelain"], cancellationToken).ConfigureAwait(false);
        var path = GitWorktrees.Normal(worktree);
        return listed.Exit == 0
            ? GitWorktrees.Parse(listed.Output).Find(w => (w.Prunable || w.Locked is not null) && string.Equals(GitWorktrees.Normal(w.Path), path, StringComparison.Ordinal))
            : null;
    }

    // why: the HEAD of a detached tree's entry can be the only name of the commits made there, and git may delete them once the entry is gone
    private static async ValueTask<Error?> OnlyName(string repoPath, string worktree, string head, CancellationToken cancellationToken)
    {
        var loose = await GitProcess.Run(repoPath, ["log", "-1", "--format=%H", head, "--not", "--branches", "--remotes"], cancellationToken).ConfigureAwait(false);
        return loose.Exit == 0 && loose.Output.Length == 0   // nothing listed: a branch holds the commit
            ? null
            : SindriErrors.LaunchRepoMissing.With($"{worktree} is not used: its folder is gone, and the entry git still has for it may be the only name of the commits made there ({head} is on no branch, or git could not tell). Keep them with git -C {repoPath} branch <name> {head}, then start again. If the folder was only moved, run git -C {repoPath} worktree repair <new folder> instead");
    }
}
