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
/// <param name="files">Reads the written file, whose hash counts the settings files too.</param>
internal sealed class WriteWorkshopDraftService(ICallerContextAccessor callers, WorkshopWorktrees worktrees, IWorkshopDrafts drafts, IWorkshopFiles files) : IService<WriteWorkshopDraftRequest, WriteWorkshopDraftResponse>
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
        if (written.IsError)
        {
            return written.Error;
        }

        // why: the hash that approval takes is the one of the file and the settings it names, not the draft's
        var kept = await files.Read(found.Value.Worktree, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new WriteWorkshopDraftResponse(found.Value.Repo, written.Value, kept.Value.Hash);
    }
}
