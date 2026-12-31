using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>The worktrees.</summary>
/// <param name="Worktrees">Tracked ones first, then the ones nobody tracks.</param>
/// <param name="Cap">How many tracked worktrees one repo may hold (<c>WorktreeNames.PerRepoCap</c>, the number 'worktree create' refuses at); a client counts the tracked rows of a repo that are not missing against it, as create does.</param>
/// <param name="PendingRepos">In a cached list: repos whose untracked worktrees were not listed yet. Omitted when there are none.</param>
/// <param name="UnreadRepos">Repos whose untracked worktrees could not be listed in time. Omitted when every scan finished.</param>
public sealed record ListWorktreesResponse(
    IReadOnlyList<WorktreeView> Worktrees,
    int? Cap = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? UnreadRepos = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? PendingRepos = null);
