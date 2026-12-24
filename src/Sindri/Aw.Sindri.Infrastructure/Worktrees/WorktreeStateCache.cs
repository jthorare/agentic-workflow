using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>The worktree states in memory (issue 6005). Stub: nothing is read yet.</summary>
/// <param name="inspector">The disk and git reads.</param>
/// <param name="clock">The time of a read.</param>
internal sealed class WorktreeStateCache(IWorktreeInspector inspector, TimeProvider clock) : IWorktreeStates
{
    public WorktreeStateRead? Read(ManagedWorktree worktree, string? mergedHead) => throw new NotSupportedException($"{inspector} {clock}");

    public IReadOnlyList<UntrackedWorktree>? Untracked(string repoRoot, IReadOnlySet<string> tracked) => throw new NotSupportedException();

    public ValueTask ReadNext(CancellationToken cancellationToken) => throw new NotSupportedException();
}
