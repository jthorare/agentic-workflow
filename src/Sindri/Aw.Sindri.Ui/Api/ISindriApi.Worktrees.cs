using Aw.Kernel;
using Aw.Sindri.Contracts.Worktrees;

namespace Aw.Sindri.Ui.Api;

/// <summary>The worktree calls (<see cref="ISindriApi"/>, continued).</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/worktrees: the tracked worktrees of every repo, then the ones nobody tracks.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The worktrees, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<WorktreeList>> ListWorktrees(Uri api, CancellationToken cancellationToken);

    /// <summary>One repo's worktrees, read from git now: what the page reads before it asks to remove one (issue 6005).</summary>
    /// <param name="api">The API's base URL.</param>
    /// <param name="repo">The repo.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The list, or the refusal.</returns>
    public Task<Result<WorktreeList>> ReadWorktrees(Uri api, string repo, CancellationToken cancellationToken);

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
