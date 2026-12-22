using Aw.Kernel;
using Aw.Sindri.Ui.Api.Worktrees;

namespace Aw.Sindri.Ui.Api;

/// <summary>The worktree calls (<see cref="ISindriApi"/>, continued).</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/worktrees: the tracked worktrees of every repo, then the ones nobody tracks.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The worktrees, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<WorktreeList>> ListWorktrees(Uri api, CancellationToken cancellationToken);

    /// <summary>GET /sindri/worktrees?id=…&amp;untracked=…: reads again only what an earlier list couldn't check.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="ids">The tracked worktrees to read; one that is gone is not in the answer.</param>
    /// <param name="untrackedOf">The repos whose untracked worktrees to read.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Only those worktrees, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<WorktreeList>> ListWorktreesAgain(Uri api, IReadOnlyList<string> ids, IReadOnlyList<string> untrackedOf, CancellationToken cancellationToken);

    /// <summary>POST /sindri/worktrees/sweep: lists (dry run) or removes the tracked worktrees that are clean and merged. Never forced.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="apply">True removes; false only lists what would go.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What the sweep found, the API's refusal (SND-AUTH-002 for a caller that is not the person), or SND-UI-002/003.</returns>
    public Task<Result<SweepWorktreesResult>> SweepWorktrees(Uri api, bool apply, CancellationToken cancellationToken);

    /// <summary>DELETE /sindri/worktrees/{worktreeId}: removes one tracked worktree. Never forced.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="worktreeId">The tracked id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The removed worktree, the API's refusal (SND-WT-004 when it has changes, SND-AUTH-002, SND-WT-006, SND-WT-007), or SND-UI-002/003.</returns>
    public Task<Result<RemovedWorktree>> RemoveWorktree(Uri api, string worktreeId, CancellationToken cancellationToken);
}
