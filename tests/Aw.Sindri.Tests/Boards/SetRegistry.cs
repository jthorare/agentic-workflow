using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The worktree registry as a list: what a test says is registered.</summary>
internal sealed class SetRegistry : IWorktreeRegistry
{
    internal List<ManagedWorktree> Held { get; } = [];

    public ValueTask<IReadOnlyList<ManagedWorktree>> List(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<ManagedWorktree>>([.. Held]);

    public ValueTask Add(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        _ = Held.RemoveAll(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal));
        Held.Add(worktree);
        return ValueTask.CompletedTask;
    }

    public ValueTask Remove(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        _ = Held.RemoveAll(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal));
        return ValueTask.CompletedTask;
    }
}
