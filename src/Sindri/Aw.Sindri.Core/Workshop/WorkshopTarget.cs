namespace Aw.Sindri.Core.Workshop;

/// <summary>The checkout a workshop call is about.</summary>
/// <param name="Repo">The repo's name in the profile.</param>
/// <param name="Root">The repo's main checkout, with links resolved.</param>
/// <param name="Worktree">The checkout's absolute path.</param>
public sealed record WorkshopTarget(string Repo, string Root, string Worktree);
