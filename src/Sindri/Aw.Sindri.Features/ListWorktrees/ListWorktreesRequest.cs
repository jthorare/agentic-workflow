using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>List worktrees ('sindri worktree list'; GET /sindri/worktrees; MCP worktree_list).</summary>
/// <param name="Repo">One repo, or null for the caller's repo (a person with no repo sees every repo).</param>
/// <param name="Stale">Only worktrees a sweep could remove, the ones whose folder is gone, the ones that were not read in time and the ones nobody tracks.</param>
/// <param name="Cached">Answer from the last background reads and start no git (the app's page, issue 6005). A row says when it was read; a tree nobody read yet is not read.</param>
internal sealed record ListWorktreesRequest(string? Repo = null, bool Stale = false, bool Cached = false) : IQuery<ListWorktreesResponse>;
