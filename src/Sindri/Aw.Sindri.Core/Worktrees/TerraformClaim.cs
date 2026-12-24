namespace Aw.Sindri.Core.Worktrees;

/// <summary>A Terraform root two worktrees change.</summary>
/// <param name="Root">The root directory ('' for the repo root).</param>
/// <param name="Holders">The branches of the other worktrees that changed files inside it.</param>
public sealed record TerraformClaim(string Root, IReadOnlyList<string> Holders);
