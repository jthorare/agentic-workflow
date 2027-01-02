using Aw.Kernel.Services;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.CreateWorktree;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Features.RemoveWorktree;
using Aw.Sindri.Features.SweepWorktrees;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The worktree manager's routes (D13): GET /sindri/worktrees[?repo=&amp;stale=true] lists tracked worktrees and untracked ones, POST /sindri/worktrees '{branch, repo?, issue?, base?}' makes one (base: a commit, a branch or 'origin/&lt;branch&gt;'; SND-WT-008 when unknown), DELETE /sindri/worktrees/{worktreeId}
/// removes one (never forced; SND-WT-004 for changes) and POST /sindri/worktrees/sweep '{repo?, apply}' lists or removes the clean merged ones (a person or an agent session; a session: only the ones it made). A session works on its own repo and its own worktrees.
/// </summary>
internal static class WorktreeEndpoints
{
    internal static RouteGroupBuilder MapWorktreeReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/worktrees", static async (string? repo, bool? stale, bool? cached, IService<ListWorktreesRequest, ListWorktreesResponse> service, CancellationToken ct)
            => (await service.Handle(new ListWorktreesRequest(repo, stale == true, cached == true), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Worktrees.WorktreeList>();
        return group;
    }

    internal static RouteGroupBuilder MapWorktreeWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/worktrees", static async (CreateWorktreeRequest request, IService<CreateWorktreeRequest, WorktreeView> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Projects.Http.CreateWorktreeRequest, Contracts.Projects.Http.WorktreeView>();
        _ = group.MapDelete("/worktrees/{worktreeId}", static async (string worktreeId, IService<RemoveWorktreeRequest, RemovedManagedWorktree> service, CancellationToken ct)
            => (await service.Handle(new RemoveWorktreeRequest(worktreeId), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Worktrees.RemovedWorktree>();
        _ = group.MapPost("/worktrees/sweep", static async (SweepWorktreesRequest request, IService<SweepWorktreesRequest, SweepWorktreesResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Worktrees.SweepWorktreesBody, Contracts.Worktrees.SweepWorktreesResult>();
        return group;
    }
}
