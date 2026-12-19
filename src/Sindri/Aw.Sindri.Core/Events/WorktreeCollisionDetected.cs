using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>The collision radar found two active worktrees of one repo that change the same files or the same Terraform root (#5511 PR 4).</summary>
/// <param name="Repo">The repo (owner/name).</param>
/// <param name="First">The first worktree's id (the one that sorts first).</param>
/// <param name="Second">The second worktree's id.</param>
/// <param name="Files">The overlapping files, sorted; for a Terraform root every file each tree changed inside it.</param>
/// <param name="TerraformRoot">The shared Terraform root directory, or null for a plain file overlap.</param>
/// <param name="Severity">Blocking for a Terraform root, Warning for a file overlap.</param>
public sealed record WorktreeCollisionDetected(string Repo, WorktreeId First, WorktreeId Second, IReadOnlyList<string> Files, string? TerraformRoot, CollisionSeverity Severity);
