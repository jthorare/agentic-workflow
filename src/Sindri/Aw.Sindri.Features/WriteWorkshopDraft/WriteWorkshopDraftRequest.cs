using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.WriteWorkshopDraft;

/// <summary>A person writes the draft they read.</summary>
/// <param name="Hash">The hash of the draft the person read.</param>
/// <param name="Repo">A repo of the profile, or null.</param>
/// <param name="Worktree">A folder in one of its checkouts, or null for the repo's main one.</param>
internal sealed record WriteWorkshopDraftRequest(string Hash, string? Repo = null, string? Worktree = null) : ICommand<WriteWorkshopDraftResponse>;
