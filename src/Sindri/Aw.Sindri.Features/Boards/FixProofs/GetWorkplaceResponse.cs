namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>The worktree of the work; both are null when there is none.</summary>
/// <param name="Repo">The repo's name in the profile.</param>
/// <param name="Path">The worktree's path.</param>
internal sealed record GetWorkplaceResponse(string? Repo, string? Path);
