using Aw.Kernel;
using Aw.Sindri.Core;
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

    public ValueTask<Result<IReadOnlyList<ManagedWorktree>>> ReadForWrite(CancellationToken cancellationToken) =>
        ValueTask.FromResult(Unreadable
            ? Results.Failure<IReadOnlyList<ManagedWorktree>>(SindriErrors.WorktreeRegistryUnusable.With("The test worktree registry is unreadable"))
            : Results.Success<IReadOnlyList<ManagedWorktree>>([.. Held]));

    public ValueTask<Result<Unit>> Add(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        if (Unreadable)
        {
            return ValueTask.FromResult<Result<Unit>>(SindriErrors.WorktreeRegistryUnusable.With("The test worktree registry is unreadable"));
        }

        _ = Held.RemoveAll(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal));
        Held.Add(worktree);
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    public ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        if (Unreadable)
        {
            return ValueTask.FromResult<Result<Unit>>(SindriErrors.WorktreeRegistryUnusable.With("The test worktree registry is unreadable"));
        }

        _ = Held.RemoveAll(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal));
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }
}
