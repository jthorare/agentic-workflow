using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Core.Ports;

/// <summary>
/// A checkout's branch as a diff, for the duplicate check (issue 4928). An implementation must read git objects only (never the working
/// tree), change nothing in the repo, never touch a network, refuse a ref that could read as an option, and clear the git environment the
/// way <see cref="IRepoSnapshot"/> does.
/// </summary>
public interface IRepoDiff
{
    /// <summary>The main checkout of the repo a path is in: a linked worktree answers its main checkout's folder.</summary>
    /// <param name="path">A checkout or a worktree.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The main checkout's full path; SND-CODEIDX-002 when the path is not in a git repo.</returns>
    public ValueTask<Result<string>> MainCheckout(string path, CancellationToken cancellationToken);

    /// <summary>The files changed from the merge base of <paramref name="baseRef"/> and <paramref name="headRef"/> to the head.</summary>
    /// <param name="path">The checkout or worktree the refs are read in.</param>
    /// <param name="baseRef">The base; null for the first default branch ref that exists (origin/HEAD, main, origin/main, master, origin/master).</param>
    /// <param name="headRef">The head; null for HEAD.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The changes; SND-CODEIDX-012 for a ref that is empty or starts with '-', 002 for a ref git can't resolve or two refs with no merge base.</returns>
    public ValueTask<Result<RepoChanges>> Changes(string path, string? baseRef, string? headRef, CancellationToken cancellationToken);

    /// <summary>A file's text at a commit.</summary>
    /// <param name="path">The checkout or worktree.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="file">The repo-relative path.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The UTF-8 text, or null when the commit has no such file or it is over <see cref="CodeIndexRules.MaxDiffFileBytes"/>.</returns>
    public ValueTask<Result<string?>> Text(string path, CommitSha commit, string file, CancellationToken cancellationToken);
}
