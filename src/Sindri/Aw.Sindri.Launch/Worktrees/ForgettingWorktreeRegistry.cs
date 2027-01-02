using Aw.Kernel;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>The registry, which throws the remembered state away at every write (issue 6005): create, remove and sweep all write their record here.</summary>
/// <param name="inner">The registry itself.</param>
/// <param name="states">What is remembered.</param>
internal sealed class ForgettingWorktreeRegistry(IWorktreeRegistry inner, IWorktreeStates states) : IWorktreeRegistry, IDisposable
{
    public void Dispose() => (inner as IDisposable)?.Dispose();

    public ValueTask<IReadOnlyList<ManagedWorktree>> List(CancellationToken cancellationToken) => inner.List(cancellationToken);

    public ValueTask<IReadOnlyList<ManagedWorktree>?> Known(CancellationToken cancellationToken) => inner.Known(cancellationToken);

    public ValueTask<Result<IReadOnlyList<ManagedWorktree>>> ReadForWrite(CancellationToken cancellationToken) => inner.ReadForWrite(cancellationToken);

    public ValueTask<Result<Unit>> Add(ManagedWorktree worktree, CancellationToken cancellationToken) => Writing(worktree, inner.Add(worktree, cancellationToken));

    public ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, CancellationToken cancellationToken) => Writing(worktree, inner.Remove(worktree, cancellationToken));

    // after the write, so a read that starts between cannot keep what was there before; whatever the write answers, git may have changed the tree
    private async ValueTask<Result<Unit>> Writing(ManagedWorktree worktree, ValueTask<Result<Unit>> write)
    {
        try
        {
            return await write.ConfigureAwait(false);
        }
        finally
        {
            states.Forget(worktree.RepoRoot, worktree.Path);
        }
    }
}
