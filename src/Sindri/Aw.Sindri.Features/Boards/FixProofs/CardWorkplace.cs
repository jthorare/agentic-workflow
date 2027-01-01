namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Where a card's work is.</summary>
/// <param name="RepoPath">The repo's main checkout.</param>
/// <param name="Folder">The worktree the card's work is in.</param>
/// <param name="Repo">The repo's name in the profile.</param>
internal sealed record CardWorkplace(string RepoPath, string Folder, string Repo);
