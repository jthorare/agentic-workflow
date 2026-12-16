using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.CreateWorktree;

/// <summary>Make a tracked worktree ('sindri worktree create'; POST /sindri/worktrees; MCP worktree_create).</summary>
/// <param name="Branch">The branch to check out; it is made at the repo's main branch when it does not exist.</param>
/// <param name="Repo">The profile's repo name; null takes the caller's X-Sindri-Repo.</param>
/// <param name="Issue">An issue key that prefixes the folder name, or null.</param>
internal sealed record CreateWorktreeRequest(string Branch, string? Repo = null, string? Issue = null) : ICommand<WorktreeView>;
