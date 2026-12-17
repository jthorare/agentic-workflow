namespace Aw.Sindri.Core.Worktrees;

/// <summary>Port: the worktrees the manager made and tracks, kept in a file under the Sindri home (never in the repo).</summary>
public interface IWorktreeRegistry
{
    /// <summary>Every tracked worktree, oldest first.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The records; none when nothing was made.</returns>
    public ValueTask<IReadOnlyList<ManagedWorktree>> List(CancellationToken cancellationToken);

    /// <summary>Tracks <paramref name="worktree"/>; a record with the same id is replaced.</summary>
    /// <param name="worktree">The record.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that ends when the record is stored.</returns>
    public ValueTask Add(ManagedWorktree worktree, CancellationToken cancellationToken);

    /// <summary>Stops tracking <paramref name="worktree"/>; one that is not tracked is a no-op.</summary>
    /// <param name="worktree">The record.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that ends when the record is gone.</returns>
    public ValueTask Remove(ManagedWorktree worktree, CancellationToken cancellationToken);
}
