namespace Aw.Sindri.Ui.Api.Worktrees;

/// <summary>GET /sindri/worktrees.</summary>
/// <param name="Worktrees">Tracked ones first, then the ones nobody tracks.</param>
/// <param name="Cap">How many tracked worktrees one repo may hold; null when not served.</param>
/// <param name="UntrackedNotRead">The repos whose untracked worktrees are missing from the list, because git did not name them in time; null when not served.</param>
internal sealed record WorktreeList(IReadOnlyList<WorktreeView> Worktrees, int? Cap = null, IReadOnlyList<string>? UntrackedNotRead = null);
