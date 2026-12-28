namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Where a card's work is.</summary>
/// <param name="RepoPath">The repo's main checkout.</param>
/// <param name="Folder">The worktree of the card's newest agent.</param>
internal sealed record CardWorkplace(string RepoPath, string Folder);
