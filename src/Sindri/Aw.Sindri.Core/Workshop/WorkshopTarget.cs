namespace Aw.Sindri.Core.Workshop;

/// <summary>The checkout a workshop call is about.</summary>
/// <param name="Repo">The repo's name in the profile.</param>
/// <param name="Worktree">The checkout's absolute path.</param>
public sealed record WorkshopTarget(string Repo, string Worktree);
