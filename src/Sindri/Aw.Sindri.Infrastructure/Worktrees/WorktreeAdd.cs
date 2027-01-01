using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>What every 'git worktree add' of Sindri shares: when a failed one is worth a second try, and the add of a detached worktree with that second try.</summary>
internal static class WorktreeAdd
{
    /// <summary>
    /// Whether a prune beside the add deleted a folder that the add was using (issue 6852): git's own maintenance starts one after a fetch or a commit. It can take '.git/worktrees' while that is
    /// empty, or the add's own folder in it, and git names whatever it missed next. So the rule is the place and not each message: something under '.git/worktrees/' is gone.
    /// </summary>
    internal static bool PruneBroke(string failure) =>
        failure.Contains(".git/worktrees/", StringComparison.Ordinal)
        && (failure.Contains("No such file or directory", StringComparison.Ordinal) || failure.Contains("not a git repository: ", StringComparison.Ordinal));

    /// <summary>Makes a detached worktree, and tries once more when a prune broke the add (issue 6881). It has no time bound and ends with git or with the caller's cancellation, which ends git's own children too.</summary>
    /// <param name="git">The git executable (a path or a name on PATH).</param>
    /// <param name="repository">The repo's folder.</param>
    /// <param name="path">Where the worktree goes.</param>
    /// <param name="start">The commit or ref it starts at; null for the repo's HEAD.</param>
    /// <param name="cancellationToken">Cancels the add.</param>
    /// <returns>The last add: exit 0 when the worktree was made.</returns>
    internal static async Task<GitRun> Detached(string git, string repository, string path, string? start, CancellationToken cancellationToken)
    {
        string[] add = start is null ? ["worktree", "add", "--quiet", "--detach", path] : ["worktree", "add", "--quiet", "--detach", path, start];
        var made = await GitProcess.RunUnbounded(git, repository, add, cancellationToken, wholeTree: true).ConfigureAwait(false);
        if (made.Exit != 0 && PruneBroke(made.Error))
        {
            made = await GitProcess.RunUnbounded(git, repository, add, cancellationToken, wholeTree: true).ConfigureAwait(false);
        }

        return made;
    }
}
