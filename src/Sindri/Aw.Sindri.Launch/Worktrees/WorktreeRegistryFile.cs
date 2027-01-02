using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>The registry file's shape.</summary>
/// <param name="Worktrees">The tracked worktrees, oldest first.</param>
internal sealed record WorktreeRegistryFile(List<ManagedWorktree> Worktrees);
