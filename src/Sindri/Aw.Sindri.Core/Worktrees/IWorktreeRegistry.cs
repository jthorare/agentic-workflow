using Aw.Kernel;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>Port: the worktrees the manager made and tracks, kept in a file under the Sindri home (never in the repo).</summary>
public interface IWorktreeRegistry
{
    /// <summary>Every tracked worktree, in the order their paths were first tracked.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The records; none when nothing was made or the file cannot be read.</returns>
    public ValueTask<IReadOnlyList<ManagedWorktree>> List(CancellationToken cancellationToken);

    /// <summary><see cref="List"/> for a caller that acts on what is missing: it tells a registry that holds nothing from one that can't be read.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The records, or null when there is no registry to read: its file is missing or damaged.</returns>
    public ValueTask<IReadOnlyList<ManagedWorktree>?> Known(CancellationToken cancellationToken);

    /// <summary>Reads the registry for a mutating caller: a missing file is empty, while a damaged or unreadable file is refused with SND-WT-009 naming its path.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The records, or SND-WT-009 when the file is damaged or unreadable.</returns>
    public ValueTask<Result<IReadOnlyList<ManagedWorktree>>> ReadForWrite(CancellationToken cancellationToken);

    /// <summary>Tracks <paramref name="worktree"/>; a record with the same id is replaced. Refuses with SND-WT-009 and leaves the file untouched when it is damaged or unreadable.</summary>
    /// <param name="worktree">The record.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit when stored, or SND-WT-009 when the file is damaged or unreadable.</returns>
    public ValueTask<Result<Unit>> Add(ManagedWorktree worktree, CancellationToken cancellationToken);

    /// <summary>Stops tracking <paramref name="worktree"/>; one that is not tracked (or a missing file) is a no-op. Refuses with SND-WT-009 and leaves the file untouched when it is damaged or unreadable.</summary>
    /// <param name="worktree">The record.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit when removed or absent, or SND-WT-009 when the file is damaged or unreadable.</returns>
    public ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, CancellationToken cancellationToken);
}
