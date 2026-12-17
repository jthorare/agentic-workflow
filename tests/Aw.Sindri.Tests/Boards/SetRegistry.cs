using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The worktree registry as a list: what a test says is registered.</summary>
internal sealed class SetRegistry : IWorktreeRegistry
{
    internal List<ManagedWorktree> Held { get; } = [];

    /// <summary>Whether the registry's file is missing or damaged.</summary>
    internal bool Unreadable { get; set; }

    public ValueTask<IReadOnlyList<ManagedWorktree>?> Known(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<ManagedWorktree>?>(Unreadable ? null : [.. Held]);

    public ValueTask<IReadOnlyList<ManagedWorktree>> List(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<ManagedWorktree>>(Unreadable ? [] : [.. Held]);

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
