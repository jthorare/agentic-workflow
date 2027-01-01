namespace Aw.Sindri.Core.Workshop;

/// <summary>Where the commits of a worktree come from.</summary>
/// <param name="Commit">The worktree's current commit (40 hex digits), or null when git can't read it.</param>
/// <param name="Doubt">Why they may come from somebody else, such as a fork; null when they are the repo's own.</param>
public sealed record WorkshopOrigin(string? Commit, string? Doubt);
