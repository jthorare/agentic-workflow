using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The draft calls of the fake: settable answers, each call recorded with the other workshop calls.</summary>
internal sealed partial class FakeSindriApi
{
    /// <summary>What GetWorkshopDraft answers.</summary>
    public Result<WorkshopDraftView>? WorkshopDraft { get; set; }

    /// <summary>What WriteWorkshopDraft answers.</summary>
    public Result<WrittenWorkshopDraftView>? WrittenWorkshopDraft { get; set; }

    /// <inheritdoc />
    public Task<Result<WorkshopDraftView>> GetWorkshopDraft(Uri api, string worktree, CancellationToken cancellationToken) => Recorded("draft " + worktree, WorkshopDraft);

    /// <inheritdoc />
    public Task<Result<WrittenWorkshopDraftView>> WriteWorkshopDraft(Uri api, WriteWorkshopDraftBody body, CancellationToken cancellationToken) => Recorded("write " + body.Hash, WrittenWorkshopDraft);
}
