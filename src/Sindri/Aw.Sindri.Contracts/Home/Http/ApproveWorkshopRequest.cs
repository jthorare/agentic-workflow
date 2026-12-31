namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>A person's yes to the steps they read.</summary>
/// <param name="Hash">The hash of the steps the person saw.</param>
/// <param name="Repo">The repo's name, or null.</param>
/// <param name="Worktree">The worktree's absolute path, or null for the repo's main checkout.</param>
/// <param name="Commit">The commit the person saw, for a worktree whose commits may come from somebody else.</param>
public sealed record ApproveWorkshopRequest(string Hash, string? Repo = null, string? Worktree = null, string? Commit = null);
