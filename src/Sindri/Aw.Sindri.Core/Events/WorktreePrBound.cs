using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A tracked worktree was bound to a PR, or unbound.</summary>
/// <param name="Worktree">The worktree.</param>
/// <param name="PrimaryPr">The PR ('owner/name#42'), or null to unbind.</param>
public sealed record WorktreePrBound(WorktreeId Worktree, string? PrimaryPr);
