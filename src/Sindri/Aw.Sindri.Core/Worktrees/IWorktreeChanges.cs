using Aw.Kernel;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>Port: what one worktree changed against the commit it started at, for the collision radar (#5511 PR 4). Reads only; never fetches, never writes.</summary>
public interface IWorktreeChanges
{
    /// <summary>A cheap stamp of the tree: its HEAD commit, the folder's modification time and the index file's. A tree with the same stamp as last time is not read again, so a nested edit to an already tracked file shows only when the caller's own age limit forces a read.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>The stamp, or null when git can't read the tree.</returns>
    public ValueTask<string?> Fingerprint(string path, CancellationToken cancellationToken);

    /// <summary>The files the tree changed: <c language="text">git diff --name-only &lt;base&gt;...HEAD</c> and <c language="text">git status --porcelain</c>, joined.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="baseCommit">The 40-hex commit the branch started at.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>Repo-relative paths with '/' separators in ordinal order, or an error when git failed.</returns>
    public ValueTask<Result<IReadOnlyList<string>>> Changed(string path, string baseCommit, CancellationToken cancellationToken);
}
