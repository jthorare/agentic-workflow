using Aw.Kernel;

namespace Aw.Sindri.Core.Workflow.Engine.Runtime;

/// <summary>What a committed change added and removed. The secret scan of pushed commits ('sindri scrub --pushed') reads the added lines; nothing reads the deleted paths today.</summary>
public interface IDiffContent
{
    /// <summary>The lines <paramref name="head"/> holds that <paramref name="baseCommit"/> does not.</summary>
    /// <param name="worktree">The worktree.</param>
    /// <param name="baseCommit">The commit, or the tree, to compare with.</param>
    /// <param name="head">The commit that added the lines.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Each added line with its path (relative to the worktree, '/' separated) and its 1-based line number in the new file; an error when the worktree or a commit can't be read, or when the diff ends before every added line has come.</returns>
    public ValueTask<Result<IReadOnlyList<(string Path, int Line, string Text)>>> AddedLines(string worktree, string baseCommit, string head, CancellationToken cancellationToken);

    /// <summary>The files git itself calls binary among those <paramref name="head"/> changed. The secret scan asks only when an added line holds a NUL byte.</summary>
    /// <param name="worktree">The worktree.</param>
    /// <param name="baseCommit">The commit, or the tree, to compare with.</param>
    /// <param name="head">The commit that added the lines.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The paths, spelled as <see cref="AddedLines"/> spells them; an error when the worktree or a commit can't be read.</returns>
    public ValueTask<Result<IReadOnlySet<string>>> BinaryPaths(string worktree, string baseCommit, string head, CancellationToken cancellationToken);

    /// <summary>The paths the commits from <paramref name="baseCommit"/> to the worktree's HEAD deleted.</summary>
    /// <param name="worktree">The worktree.</param>
    /// <param name="baseCommit">The commit to compare with.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The deleted paths in ordinal order; an error when the worktree or the commit can't be read.</returns>
    public ValueTask<Result<IReadOnlyList<string>>> DeletedPaths(string worktree, string baseCommit, CancellationToken cancellationToken);
}
