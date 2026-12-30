using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Workshop.Learn;

namespace Aw.Sindri.Features.DraftWorkshop;

/// <summary>Drafts the workshop file of a checkout. It writes nothing and starts nothing.</summary>
/// <param name="worktrees">Finds the checkout.</param>
/// <param name="drafts">Reads the checkout's files.</param>
/// <param name="routes">Reads existing proofs without contacting the app.</param>
internal sealed class DraftWorkshopService(WorkshopWorktrees worktrees, IWorkshopDrafts drafts, IWorkshopRouteProber routes) : IService<DraftWorkshopRequest, DraftWorkshopResponse>
{
    /// <inheritdoc />
    public async ValueTask<Result<DraftWorkshopResponse>> Handle(DraftWorkshopRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await worktrees.Find(request.Repo, request.Worktree, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var draft = await drafts.Draft(found.Value.Worktree, cancellationToken).ConfigureAwait(false);
        return draft.IsError
            ? draft.Error
            : new DraftWorkshopResponse(found.Value.Repo, found.Value.Worktree, draft.Value.Plan.Hash, draft.Value.Exists, draft.Value.From, draft.Value.Notes, draft.Value.Plan.Steps, routes.Read(found.Value.Worktree));
    }
}
