namespace Aw.Meta.Core.Worktrees;

/// <summary>What a keep or a release found on the worktree before it changed the lock.</summary>
/// <param name="Path">The worktree's directory, as git lists it.</param>
/// <param name="WasKept">Whether the tree was locked before the call.</param>
/// <param name="PreviousReason">That lock's reason; null when there was no lock or it had no reason.</param>
public sealed record KeepOutcome(string Path, bool WasKept, string? PreviousReason);
