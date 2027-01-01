using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.WriteWorkshopDraft;

/// <summary>Writes the draft that the owner read. The checkout is drafted again: when the steps are no longer the ones the hash names, nothing is written.</summary>
/// <param name="callers">The caller.</param>
/// <param name="worktrees">Finds the checkout.</param>
/// <param name="drafts">Drafts and writes.</param>
internal sealed class WriteWorkshopDraftService(ICallerContextAccessor callers, WorkshopWorktrees worktrees, IWorkshopDrafts drafts) : IService<WriteWorkshopDraftRequest, WriteWorkshopDraftResponse>
{
    /// <inheritdoc />
    public async ValueTask<Result<WriteWorkshopDraftResponse>> Handle(WriteWorkshopDraftRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "writing the file that says how a repo's app starts") is { } refused)
        {
            return refused;
        }

        var found = await worktrees.Find(request.Repo, request.Worktree, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var draft = await drafts.Draft(found.Value.Worktree, cancellationToken).ConfigureAwait(false);
        if (draft.IsError)
        {
            return draft.Error;
        }

        if (!string.Equals(draft.Value.Plan.Hash, request.Hash, StringComparison.Ordinal))
        {
            return SindriErrors.WorkshopChanged.With("the draft is no longer the one you read (fix: sindri workshop draft)");
        }

        var written = await drafts.Write(found.Value.Worktree, draft.Value.Plan, cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : new WriteWorkshopDraftResponse(found.Value.Repo, written.Value, draft.Value.Plan.Hash);
    }
}
