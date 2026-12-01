namespace Aw.Meta.Features.WorktreeKeep;

/// <summary>The KeepWorktree response.</summary>
/// <param name="Path">The worktree's directory, as git lists it.</param>
/// <param name="Kept">Whether the tree is kept now: true after a keep, false after a release.</param>
/// <param name="Reason">The reason it is kept for now; null after a release.</param>
/// <param name="WasKept">Whether the tree was already locked before this call (a keep then replaced the reason; a release had something to release).</param>
/// <param name="PreviousReason">The reason of the lock that was there before; null when there was none or it had no reason.</param>
public sealed record KeepWorktreeResponse(string Path, bool Kept, string? Reason, bool WasKept, string? PreviousReason);
