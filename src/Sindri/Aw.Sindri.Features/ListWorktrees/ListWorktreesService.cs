using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>
/// Lists the tracked worktrees with what the disk says, then the ones nobody tracks: every other worktree git lists for the repo and each folder under its '.claude/worktrees'. A session sees only its own repo.
/// A person with no repo named sees every repo that has a tracked worktree. Reads only.
/// </summary>
/// <param name="access">The caller and repo checks.</param>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="inspector">The disk and git reads.</param>
internal sealed class ListWorktreesService(WorktreeAccess access, IWorktreeRegistry registry, IWorktreeInspector inspector) : IService<ListWorktreesRequest, ListWorktreesResponse>
{
    public async ValueTask<Result<ListWorktreesResponse>> Handle(ListWorktreesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = access.Caller();
        if (caller.IsError)
        {
            return caller.Error;
        }

        var named = request.Repo ?? caller.Value.Repo?.Value;
        var repo = named is null ? null : await access.Repo(named, caller.Value, cancellationToken).ConfigureAwait(false);
        if (repo is { IsError: true } failed)
        {
            return failed.Error;
        }

        return new ListWorktreesResponse(await Collect(repo?.Value, request.Stale, cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<List<WorktreeView>> Collect((string Name, string Root)? repo, bool stale, CancellationToken cancellationToken)
    {
        var tracked = (await registry.List(cancellationToken).ConfigureAwait(false)).Where(w => repo is not { } one || string.Equals(w.Repo, one.Name, StringComparison.Ordinal)).ToList();
        var views = new List<WorktreeView>();
        foreach (var worktree in tracked)
        {
            views.Add(WorktreeAccess.View(worktree, await inspector.Inspect(worktree, cancellationToken).ConfigureAwait(false)));
        }

        List<(string Name, string Root)> roots = repo is { } named ? [named] : [.. tracked.Select(static w => (Name: w.Repo, Root: w.RepoRoot)).Distinct()];
        views.AddRange(await Orphans(roots, tracked, cancellationToken).ConfigureAwait(false));
        return stale ? [.. views.Where(static v => v.Reclaimable || v.Missing || !v.Tracked)] : views;
    }

    private async ValueTask<List<WorktreeView>> Orphans(List<(string Name, string Root)> roots, List<ManagedWorktree> tracked, CancellationToken cancellationToken)
    {
        var paths = tracked.Select(static w => w.Path).ToHashSet(StringComparer.Ordinal);
        var views = new List<WorktreeView>();
        foreach (var (name, root) in roots)
        {
            foreach (var orphan in await inspector.Untracked(root, paths, cancellationToken).ConfigureAwait(false))
            {
                views.Add(new WorktreeView(WorktreeId: null, orphan.Path, name, orphan.Branch, string.Empty, Reclaimable: false, Tracked: false, Dirty: false, Merged: false, Missing: false, string.Empty));
            }
        }

        return views;
    }
}
