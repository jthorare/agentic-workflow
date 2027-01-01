using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.Api;

internal partial interface ISindriApi
{
    public Task<Result<WorkshopDraftView>> GetWorkshopDraft(Uri api, string worktree, CancellationToken cancellationToken);

    public Task<Result<WrittenWorkshopDraftView>> WriteWorkshopDraft(Uri api, WriteWorkshopDraftBody body, CancellationToken cancellationToken);
}
