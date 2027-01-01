namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>A person writes the draft they read.</summary>
/// <param name="Hash">The hash of that draft.</param>
/// <param name="Repo">A repo of the profile, or null.</param>
/// <param name="Worktree">The checkout.</param>
internal sealed record WriteWorkshopDraftBody(string Hash, string? Repo, string? Worktree);
