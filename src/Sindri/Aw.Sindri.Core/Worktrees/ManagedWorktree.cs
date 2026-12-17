namespace Aw.Sindri.Core.Worktrees;

/// <summary>A worktree 'sindri worktree create' (or the MCP tool worktree_create) made and still tracks. The tracked record is what a release names: never a path.</summary>
/// <param name="Ref">The worktree id, 'wt_' and 12 hex digits taken from the path, so the same path always has the same id.</param>
/// <param name="Repo">The profile's name of the repo.</param>
/// <param name="RepoRoot">The repo's main checkout, an absolute path.</param>
/// <param name="Branch">The branch the worktree checks out.</param>
/// <param name="Path">The worktree's absolute path, inside the repo's worktree root.</param>
/// <param name="Owner">The actor that made it ('human:cli', 'session:launch:&lt;id&gt;', 'session:mcp'); a session may release only its own.</param>
/// <param name="BaseCommit">The 40-hex commit the branch started at; a branch still there has no work to reclaim.</param>
/// <param name="Strategy">'git_worktree' or 'clove': how it was made.</param>
/// <param name="CreatedAt">When it was made.</param>
public sealed record ManagedWorktree(string Ref, string Repo, string RepoRoot, string Branch, string Path, string Owner, string BaseCommit, string Strategy, DateTimeOffset CreatedAt);
