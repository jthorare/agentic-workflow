namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>A person's yes to exactly these steps in this repo.</summary>
/// <param name="Repo">The repo's name in the profile.</param>
/// <param name="Root">The repo's folder, its main checkout with links resolved: the same name for another folder needs a new yes.</param>
/// <param name="Hash">The hash of the steps (<c>WorkshopPlan.Hash</c>).</param>
/// <param name="At">When.</param>
/// <param name="By">The actor who said it.</param>
/// <param name="Worktree">The one worktree the yes counts for, when its commits may come from somebody else; null for every worktree with the repo's own commits.</param>
/// <param name="Commit">The one commit of <paramref name="Worktree"/> the yes counts for, or null.</param>
public sealed record WorkshopApproval(string Repo, string Root, string Hash, DateTimeOffset At, string By, string? Worktree = null, string? Commit = null);
