namespace Aw.Sindri.Contracts.Workshop;

/// <summary>The body of a person's yes.</summary>
/// <param name="Hash">The hash of the steps the person saw.</param>
/// <param name="Repo">The repo's name, or null.</param>
/// <param name="Worktree">The worktree's absolute path, or null for the main checkout.</param>
/// <param name="Commit">The commit the person saw, when the view had a doubt.</param>
public sealed record ApproveWorkshopBody(string Hash, string? Repo, string? Worktree, string? Commit);
