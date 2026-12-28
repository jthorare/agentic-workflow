using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary>A worktree of a card.</summary>
/// <param name="Tree">The tree as a removal takes it.</param>
/// <param name="Run">The workflow run that made it (issue 5849; no registry holds <paramref name="Tree"/>), or null for a tracked tree.</param>
internal sealed record CardWorktree(ManagedWorktree Tree, WorkflowRunRow? Run)
{
    /// <summary>How an answer names it: a tracked tree by its id, a run's tree by its folder.</summary>
    internal string Name => Run is null ? Tree.Ref : Tree.Path;

    /// <summary>Whether more than one run fits the folder's name, so <see cref="Run"/> is only a guess.</summary>
    internal bool Unsure { get; init; }
}
