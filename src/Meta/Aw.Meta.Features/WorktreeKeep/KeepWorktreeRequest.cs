namespace Aw.Meta.Features.WorktreeKeep;

/// <summary>The KeepWorktree request: keep one worktree from every sweep ("git worktree lock"), or release it again.</summary>
/// <param name="Path">The worktree's directory.</param>
/// <param name="Reason">Why the tree is kept (one line, at most 200 characters); required to keep, refused with <paramref name="Release"/>.</param>
/// <param name="Release">Release the tree ("git worktree unlock") so the next sweep judges it by the other rules.</param>
public sealed record KeepWorktreeRequest(string Path, string? Reason = null, bool Release = false);
