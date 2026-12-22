using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>List worktrees ('sindri worktree list'; GET /sindri/worktrees; MCP worktree_list).</summary>
/// <param name="Repo">One repo, or null for the caller's repo (a person with no repo sees every repo).</param>
/// <param name="Stale">Only worktrees a sweep could remove, the ones whose folder is gone, the ones that couldn't be checked in time and the ones nobody tracks.</param>
/// <param name="Ids">Read only these tracked worktrees, for a second try at the ones a list couldn't check; an id nobody tracks any more is left out of the answer.</param>
/// <param name="UntrackedOf">Read the untracked worktrees of only these repos, for a second try at what <see cref="ListWorktreesResponse.UntrackedNotRead"/> named. With neither this nor <paramref name="Ids"/> the list is whole.</param>
internal sealed record ListWorktreesRequest(string? Repo = null, bool Stale = false, IReadOnlyList<string>? Ids = null, IReadOnlyList<string>? UntrackedOf = null) : IQuery<ListWorktreesResponse>;
