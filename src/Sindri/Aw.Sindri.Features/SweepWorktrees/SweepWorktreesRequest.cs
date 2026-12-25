using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.SweepWorktrees;

/// <summary>Remove the clean, merged tracked worktrees ('sindri worktree sweep'; POST /sindri/worktrees/sweep). Nothing is removed unless <paramref name="Apply"/> is true.</summary>
/// <param name="Repo">One repo, or null for every repo of the profile.</param>
/// <param name="Apply">True removes; false only lists what would go.</param>
/// <param name="Ids">The only worktrees to take ('wt_…'), as a dry run listed them; null takes every one that qualifies.</param>
internal sealed record SweepWorktreesRequest(string? Repo = null, bool Apply = false, IReadOnlyList<string>? Ids = null) : ICommand<SweepWorktreesResponse>;
