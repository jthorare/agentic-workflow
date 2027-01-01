using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.StartWorkshop;

/// <summary>Starts the app of a checkout with its approved steps.</summary>
/// <param name="Repo">The repo's name, or null.</param>
/// <param name="Worktree">The worktree's absolute path, or null for the repo's main checkout.</param>
internal sealed record StartWorkshopRequest(string? Repo = null, string? Worktree = null) : ICommand<WorkshopRun>;
