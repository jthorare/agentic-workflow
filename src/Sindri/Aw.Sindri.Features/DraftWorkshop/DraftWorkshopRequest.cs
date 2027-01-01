using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.DraftWorkshop;

/// <summary>Asks for the drafted workshop file of a checkout.</summary>
/// <param name="Repo">A repo of the profile, or null.</param>
/// <param name="Worktree">A folder in one of its checkouts, or null for the repo's main one.</param>
internal sealed record DraftWorkshopRequest(string? Repo = null, string? Worktree = null) : IQuery<DraftWorkshopResponse>;
