using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.ApproveWorkshop;

/// <summary>A person's yes to the steps they read.</summary>
/// <param name="Hash">The hash of the steps the person saw.</param>
/// <param name="Repo">The repo's name, or null.</param>
/// <param name="Worktree">The worktree's absolute path, or null for the repo's main checkout.</param>
internal sealed record ApproveWorkshopRequest(string Hash, string? Repo = null, string? Worktree = null) : ICommand<WorkshopApproval>;
