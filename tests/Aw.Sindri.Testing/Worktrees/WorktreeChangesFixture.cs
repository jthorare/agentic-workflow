using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Testing.Worktrees;

/// <summary>What a worktree-changes contract run works with.</summary>
/// <param name="Changes">The adapter under test.</param>
/// <param name="Path">A tree that holds nothing changed yet.</param>
/// <param name="Base">The commit the tree started at.</param>
/// <param name="Missing">A folder that holds no tree.</param>
/// <param name="Change">Makes the tree change exactly these repo-relative files (more than once adds to them).</param>
/// <param name="Move">Moves the tree on, as a commit does, without changing the file list.</param>
public sealed record WorktreeChangesFixture(IWorktreeChanges Changes, string Path, string Base, string Missing, Func<IReadOnlyList<string>, Task> Change, Func<Task> Move);
