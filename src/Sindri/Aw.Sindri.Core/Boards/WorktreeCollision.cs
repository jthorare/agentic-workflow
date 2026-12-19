using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Boards;

/// <summary>Two worktrees that overlap.</summary>
/// <param name="First">The first worktree's id (the one that sorts first).</param>
/// <param name="Second">The second worktree's id.</param>
/// <param name="Files">The files both changed, or for a Terraform root every file each changed inside it.</param>
/// <param name="TerraformRoot">The shared Terraform root directory, or null for a plain file overlap.</param>
/// <param name="Severity">Blocking when <paramref name="TerraformRoot"/> is set.</param>
public sealed record WorktreeCollision(string First, string Second, IReadOnlyList<string> Files, string? TerraformRoot, CollisionSeverity Severity);
