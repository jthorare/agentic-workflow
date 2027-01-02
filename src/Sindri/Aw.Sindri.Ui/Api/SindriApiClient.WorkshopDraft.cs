using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.Api;

/// <summary>The draft of a workshop file (<see cref="SindriApiClient"/>, continued). The write is sent once.</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<WorkshopDraftView>> GetWorkshopDraft(Uri api, string worktree, CancellationToken cancellationToken) =>
        Get<WorkshopDraftView>(api, WorkshopRoutes.Draft + "?worktree=" + Uri.EscapeDataString(worktree), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WrittenWorkshopDraftView>> WriteWorkshopDraft(Uri api, WriteWorkshopDraftBody body, CancellationToken cancellationToken) =>
        Call<WrittenWorkshopDraftView>(api, HttpMethod.Post, WorkshopRoutes.DraftWrite, cancellationToken,
            new CallOptions(Content: AwJson.Serialize(body, Json)));
}
