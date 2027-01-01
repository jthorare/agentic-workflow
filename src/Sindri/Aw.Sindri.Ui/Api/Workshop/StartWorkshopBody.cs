namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>The body of a start.</summary>
/// <param name="Repo">The repo's name, or null.</param>
/// <param name="Worktree">The worktree's absolute path, or null for the main checkout.</param>
internal sealed record StartWorkshopBody(string? Repo, string? Worktree);
