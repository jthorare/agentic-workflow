namespace Aw.Sindri.Core.Worktrees;

/// <summary>What the last background read of a tree found, and when.</summary>
/// <param name="State">The tree's state.</param>
/// <param name="At">When it was read.</param>
public sealed record WorktreeStateRead(WorktreeState State, DateTimeOffset At);

/// <summary>
/// Port: the last read of each tree from memory, with git behind it (issue 6005). A read starts no git: it answers what the last <see cref="ReadNext"/> found and asks for a new one when
/// there is none or it is old. Nothing is stored, so a restart reads again. A remove and a sweep don't use it: they read git fresh.
/// </summary>
public interface IWorktreeStates
{
    /// <summary>The last read of <paramref name="worktree"/>.</summary>
    /// <param name="worktree">The record.</param>
    /// <param name="mergedHead">The merged PR's head commit, or null.</param>
    /// <returns>The read; null when none ended yet.</returns>
    public WorktreeStateRead? Read(ManagedWorktree worktree, string? mergedHead);

    /// <summary>The trees of a repo that nobody tracks, as last listed; a folder that is gone since is left out.</summary>
    /// <param name="repoRoot">The repo's main checkout.</param>
    /// <param name="tracked">The paths the registry tracks.</param>
    /// <returns>The trees; null when no listing ended yet.</returns>
    public IReadOnlyList<UntrackedWorktree>? Untracked(string repoRoot, IReadOnlySet<string> tracked);

    /// <summary>Remembers a state that was just read fresh, so a later cached list does not fall back behind it.</summary>
    /// <param name="worktree">The record.</param>
    /// <param name="state">What git said.</param>
    public void Store(ManagedWorktree worktree, WorktreeState state);

    /// <summary>Throws away what is remembered of a tree and of its repo's listing; a read on its way is not kept either. Called for every write.</summary>
    /// <param name="repoRoot">The repo's main checkout.</param>
    /// <param name="path">The tree's folder.</param>
    public void Forget(string repoRoot, string path);

    /// <summary>Waits for the next tree or repo that was asked for and reads it.</summary>
    /// <param name="cancellationToken">Cancels the wait and the read.</param>
    /// <returns>A task that ends after one read.</returns>
    public ValueTask ReadNext(CancellationToken cancellationToken);
}
