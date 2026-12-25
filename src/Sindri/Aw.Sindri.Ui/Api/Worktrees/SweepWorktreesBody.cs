namespace Aw.Sindri.Ui.Api.Worktrees;

/// <summary>The body of POST /sindri/worktrees/sweep.</summary>
/// <param name="Repo">One repo, or null for every repo of the profile.</param>
/// <param name="Apply">True removes; false only lists what would go (the dry run).</param>
/// <param name="Ids">The only worktrees to take; null takes every one that qualifies.</param>
internal sealed record SweepWorktreesBody(string? Repo, bool Apply, IReadOnlyList<string>? Ids);
