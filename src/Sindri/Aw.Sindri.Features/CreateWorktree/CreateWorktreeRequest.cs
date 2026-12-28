using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.CreateWorktree;

/// <summary>Make a tracked worktree ('sindri worktree create'; POST /sindri/worktrees; MCP worktree_create).</summary>
/// <param name="Branch">The branch to check out; it is made at the base when it does not exist.</param>
/// <param name="Repo">The profile's repo name; null takes the caller's X-Sindri-Repo.</param>
/// <param name="Issue">An issue key that prefixes the folder name, or null.</param>
/// <param name="Base">Where the branch starts ('--base'): a commit sha, a branch, 'origin/&lt;branch&gt;' or a tag of the repo as it is now. Null takes the repo's main branch. A branch that exists is checked out as it is when the base is its own tip.</param>
/// <param name="ReuseClean">Re-point an idle tree of the caller's (clean, branch merged) to the branch in place of making a new one; no such tree: a normal create. It adds no tree, so it needs no quota.</param>
internal sealed record CreateWorktreeRequest(string Branch, string? Repo = null, string? Issue = null, string? Base = null, bool ReuseClean = false) : ICommand<WorktreeView>;
