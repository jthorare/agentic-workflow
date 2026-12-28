using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.GetWorkshop;

/// <summary>How the app of a checkout starts, and whether a person approved it.</summary>
/// <param name="Repo">The repo's name, or null.</param>
/// <param name="Worktree">The worktree's absolute path, or null for the repo's main checkout.</param>
internal sealed record GetWorkshopRequest(string? Repo, string? Worktree) : IQuery<GetWorkshopResponse>;
