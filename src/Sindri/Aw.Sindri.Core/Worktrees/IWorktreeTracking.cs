namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// Port: tells the boards which worktrees the registry holds (issue 5328). Both calls are best effort and report nothing: the tree is already made or gone when they run, so a ledger that
/// refuses the event must not fail the command. What is missed here, the 'board-pr-sweep' service records on its next run from the registry.
/// </summary>
public interface IWorktreeTracking
{
    /// <summary>Records that <paramref name="worktree"/> is tracked; a second call for the same record writes nothing.</summary>
    /// <param name="worktree">The record the registry just took.</param>
    /// <param name="cancellationToken">Cancels the reads and the append.</param>
    /// <returns>A task that ends when the event is recorded or given up.</returns>
    public ValueTask Track(ManagedWorktree worktree, CancellationToken cancellationToken);

    /// <summary>Records that <paramref name="worktree"/> is no longer tracked; one the boards don't show is a no-op.</summary>
    /// <param name="worktree">The record the registry just dropped.</param>
    /// <param name="cancellationToken">Cancels the read and the append.</param>
    /// <returns>A task that ends when the event is recorded or given up.</returns>
    public ValueTask Release(ManagedWorktree worktree, CancellationToken cancellationToken);
}
