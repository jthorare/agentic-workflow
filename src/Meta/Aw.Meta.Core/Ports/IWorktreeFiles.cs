using Aw.Kernel;

namespace Aw.Meta.Core.Ports;

/// <summary>What changed in a worktree's directory, for the sweep's change trigger.</summary>
public interface IWorktreeFiles
{
    /// <summary>
    /// The newest modification time among the files in a directory and in its entries' directories (the top two levels, shallow on purpose).
    /// Only file times count: a directory's own time, the top directory's included, is not counted, though its entries still are.
    /// Entries whose name is in <paramref name="skipNames"/> (build outputs, .git) or is OS metadata (OsMetadata.IsFileName, .DS_Store) are left out, with what is under them.
    /// Why (#4515): macOS Finder writes .DS_Store into a folder it shows, and that write bumps the folder's own time, so neither is the lane's work.
    /// The cost: a change that only deletes or renames files no longer counts, because only a folder's time showed it. That is safe for the sweep:
    /// a deleted tracked file still shows in git status, which keeps the tree, and a deleted untracked file leaves nothing to lose.
    /// </summary>
    /// <param name="directory">The worktree's directory.</param>
    /// <param name="skipNames">Entry names to skip, compared exactly.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The newest time, or an error when the directory can't be read (the caller then keeps the worktree).</returns>
    public ValueTask<Result<DateTimeOffset>> NewestChange(string directory, IReadOnlyCollection<string> skipNames, CancellationToken cancellationToken);

    /// <summary>The worktree root the repo's owner configured: $AW_WORKTREE_ROOT, else "root" in &lt;repo&gt;/.agentic-workflow/worktrees.json.</summary>
    /// <param name="repo">The team's shared checkout.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The raw text, or null when nothing is set; a missing or malformed file counts as nothing.</returns>
    public ValueTask<Result<string?>> ConfiguredRoot(string repo, CancellationToken cancellationToken);

    /// <summary>When a worktree's lock was set: the modification time of the file "locked" that "git worktree lock" writes into the worktree's git directory.</summary>
    /// <param name="gitDirectory">The worktree's own git directory (&lt;repo&gt;/.git/worktrees/&lt;id&gt;), as "git rev-parse --absolute-git-dir" prints it in the tree.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The time, or null when there is no such file or it can't be read (the caller then prints no age).</returns>
    public ValueTask<DateTimeOffset?> LockSetAt(string gitDirectory, CancellationToken cancellationToken);

    /// <summary>
    /// The physical spelling of an absolute path: every segment that is a symbolic link is followed, not only the last one, so "/tmp/x" on
    /// macOS gives "/private/tmp/x", the way git lists a worktree (#5353). Segments that do not exist stay as they are.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The physical path; the path as given when it is not absolute, its links run in a circle or a segment can't be read.</returns>
    public string Resolve(string path);
}
