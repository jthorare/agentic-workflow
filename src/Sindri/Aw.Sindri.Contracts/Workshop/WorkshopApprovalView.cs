namespace Aw.Sindri.Contracts.Workshop;

/// <summary>A person's yes.</summary>
/// <param name="Repo">The repo's name.</param>
/// <param name="Root">The repo's folder.</param>
/// <param name="Hash">The hash of the steps.</param>
/// <param name="At">When.</param>
/// <param name="By">Who.</param>
/// <param name="Worktree">The one worktree it counts for, or null for all.</param>
/// <param name="Commit">The one commit it counts for, or null.</param>
public sealed record WorkshopApprovalView(string Repo, string Root, string Hash, DateTimeOffset At, string By, string? Worktree, string? Commit);
