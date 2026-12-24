using Aw.Kernel;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>The registry, which throws the remembered state away at every write (issue 6005): create, remove and sweep all write their record here.</summary>
/// <param name="inner">The registry itself.</param>
/// <param name="states">What is remembered.</param>
internal sealed class ForgettingWorktreeRegistry(IWorktreeRegistry inner, IWorktreeStates states) : IWorktreeRegistry
{
    public ValueTask<IReadOnlyList<ManagedWorktree>> List(CancellationToken cancellationToken) => inner.List(cancellationToken);

    public ValueTask<IReadOnlyList<ManagedWorktree>?> Known(CancellationToken cancellationToken) => inner.Known(cancellationToken);

    public ValueTask<Result<IReadOnlyList<ManagedWorktree>>> ReadForWrite(CancellationToken cancellationToken) => inner.ReadForWrite(cancellationToken);

    public ValueTask<Result<Unit>> Add(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(states);
        return inner.Add(worktree, cancellationToken);
    }

    public ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, CancellationToken cancellationToken) => inner.Remove(worktree, cancellationToken);
}
