using Aw.Kernel;
using Aw.Sindri.Contracts.Worktrees;
using Aw.Sindri.Ui.Api.Worktrees;

namespace Aw.Sindri.Ui.Api;

/// <summary>The worktree calls (<see cref="SindriApiClient"/>, continued). The sweep and the remove are sent once.</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<WorktreeList>> ListWorktrees(Uri api, CancellationToken cancellationToken) =>
        Get<WorktreeList>(api, WorktreeRoutes.Root + "?cached=true", cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorktreeList>> ReadWorktrees(Uri api, string repo, CancellationToken cancellationToken) =>
        Get<WorktreeList>(api, WorktreeRoutes.Root + "?repo=" + Uri.EscapeDataString(repo), cancellationToken);

    /// <inheritdoc />
    public Task<Result<SweepWorktreesResult>> SweepWorktrees(Uri api, bool apply, CancellationToken cancellationToken) =>
        Call<SweepWorktreesResult>(api, HttpMethod.Post, WorktreeRoutes.Sweep, cancellationToken,
            new CallOptions(Content: Payload.From(new SweepWorktreesBody(Repo: null, apply), Json)));

    /// <inheritdoc />
    public Task<Result<RemovedWorktree>> RemoveWorktree(Uri api, string worktreeId, CancellationToken cancellationToken) =>
        Call<RemovedWorktree>(api, HttpMethod.Delete, WorktreeRoutes.One(worktreeId), cancellationToken);
}
