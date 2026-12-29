using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.Api;

/// <summary>The workshop calls (<see cref="SindriApiClient"/>, continued). The writes are sent once.</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<WorkshopView>> GetWorkshop(Uri api, string? repo, string? worktree, CancellationToken cancellationToken)
    {
        var query = string.Join('&', new[] { (Name: "repo", Value: repo), (Name: "worktree", Value: worktree) }
            .Where(static p => p.Value is not null).Select(static p => p.Name + "=" + Uri.EscapeDataString(p.Value!))); // why: only pairs with a value are left
        return Get<WorkshopView>(api, query.Length == 0 ? WorkshopRoutes.Root : WorkshopRoutes.Root + "?" + query, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<WorkshopApprovalView>> ApproveWorkshop(Uri api, ApproveWorkshopBody body, CancellationToken cancellationToken) =>
        Call<WorkshopApprovalView>(api, HttpMethod.Post, WorkshopRoutes.Approve, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<WorkshopRunView>> StartWorkshop(Uri api, StartWorkshopBody body, CancellationToken cancellationToken) =>
        Call<WorkshopRunView>(api, HttpMethod.Post, WorkshopRoutes.Start, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<WorkshopRunList>> ListWorkshopRuns(Uri api, CancellationToken cancellationToken) =>
        Get<WorkshopRunList>(api, WorkshopRoutes.Runs, cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkshopRunView>> GetWorkshopRun(Uri api, string run, CancellationToken cancellationToken) =>
        Get<WorkshopRunView>(api, WorkshopRoutes.Run(run), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkshopRunView>> StopWorkshop(Uri api, string run, CancellationToken cancellationToken) =>
        Call<WorkshopRunView>(api, HttpMethod.Post, WorkshopRoutes.Stop(run), cancellationToken);
}
