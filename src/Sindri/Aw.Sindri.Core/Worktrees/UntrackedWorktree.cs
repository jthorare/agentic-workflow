namespace Aw.Sindri.Core.Worktrees;

/// <summary>A worktree nobody tracks.</summary>
/// <param name="Path">Its path.</param>
/// <param name="Branch">Its branch, or empty.</param>
public sealed record UntrackedWorktree(string Path, string Branch);
