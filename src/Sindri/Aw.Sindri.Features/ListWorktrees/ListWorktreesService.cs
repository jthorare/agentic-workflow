using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Worktrees;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>
/// Lists the tracked worktrees with what the disk says, then the ones nobody tracks: every other worktree git lists for the repo and each folder under its '.claude/worktrees'. A session sees only its own repo.
/// A person with no repo named sees every repo that has a tracked worktree. Reads only.
/// Each row also carries what three other sources know (issue 5042): the folder's size from the background measure, the state of the branch's pull request from the stored PR records and the
/// live session that works in it from the collector's snapshot. None of them can fail the list or make it wait: a source with no answer leaves its field null.
/// </summary>
/// <param name="access">The caller and repo checks.</param>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="inspector">The disk and git reads.</param>
/// <param name="sizes">The measured folder sizes; a read never walks a folder.</param>
/// <param name="pulls">The PR state of each worktree's branch, from stored records.</param>
/// <param name="folders">The folders' real paths and the live session in each.</param>
/// <param name="logger">Where a PR read that threw is logged.</param>
internal sealed partial class ListWorktreesService(
    WorktreeAccess access, IWorktreeRegistry registry, IWorktreeInspector inspector, IWorktreeSizes sizes, IWorktreePulls pulls, WorktreeFolders folders, ILogger<ListWorktreesService> logger)
    : IService<ListWorktreesRequest, ListWorktreesResponse>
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

        var views = await Collect(repo?.Value, request.Stale, cancellationToken).ConfigureAwait(false);
        return new ListWorktreesResponse(await Filled(views, cancellationToken).ConfigureAwait(false), WorktreeNames.PerRepoCap);
    }

    // the three fields the registry and git don't know: each from its own source, null when the source has nothing
    private async ValueTask<List<WorktreeView>> Filled(List<WorktreeView> views, CancellationToken cancellationToken)
    {
        var states = await PrStates(views, cancellationToken).ConfigureAwait(false);
        var live = folders.Sessions(views);
        return [.. views.Select(v => v with
        {
            DiskBytes = v.Missing ? null : sizes.Read(v.Path),
            PrState = states.GetValueOrDefault(v.Path),
            Session = live.GetValueOrDefault(v.Path),
        })];
    }

    private async ValueTask<IReadOnlyDictionary<string, string>> PrStates(List<WorktreeView> views, CancellationToken cancellationToken)
    {
        try
        {
            return await pulls.States(views, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException && !cancellationToken.IsCancellationRequested)   // boundary: a PR read that throws costs the PR states, never the list
        {
            LogNoPrStates(logger, e.GetType().Name, e.Message);
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    private async ValueTask<IReadOnlyDictionary<string, string>> MergedHeads(List<ManagedWorktree> tracked, CancellationToken cancellationToken)
    {
        try
        {
            return await pulls.MergedHeads(tracked, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException && !cancellationToken.IsCancellationRequested)   // boundary: a PR read that throws costs the merged-head check, never the list
        {
            LogNoPrStates(logger, e.GetType().Name, e.Message);
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The worktree list has no PR states: the read threw {Type}: {Detail}")]
    private static partial void LogNoPrStates(ILogger logger, string type, string detail);

    private async ValueTask<List<WorktreeView>> Collect((string Name, string Root)? repo, bool stale, CancellationToken cancellationToken)
    {
        var tracked = (await registry.List(cancellationToken).ConfigureAwait(false)).Where(w => repo is not { } one || string.Equals(w.Repo, one.Name, StringComparison.Ordinal)).ToList();
        var mergedHeads = await MergedHeads(tracked, cancellationToken).ConfigureAwait(false);
        var views = new List<WorktreeView>();
        foreach (var worktree in tracked)
        {
            var state = await inspector.Inspect(worktree, cancellationToken).ConfigureAwait(false);
            if (!state.Missing && !state.Merged && await WorktreeMergedHead.Matches(inspector, worktree.Path, mergedHeads.GetValueOrDefault(worktree.Ref), cancellationToken).ConfigureAwait(false))
            {
                state = state with { Merged = true };
            }

            views.Add(WorktreeAccess.View(worktree, state));
        }

        List<(string Name, string Root)> roots = repo is { } named ? [named] : [.. tracked.Select(static w => (Name: w.Repo, Root: w.RepoRoot)).Distinct()];
        views.AddRange(await Orphans(roots, tracked, cancellationToken).ConfigureAwait(false));
        return stale ? [.. views.Where(static v => v.Reclaimable || v.Missing || !v.Tracked)] : views;
    }

    private async ValueTask<List<WorktreeView>> Orphans(List<(string Name, string Root)> roots, List<ManagedWorktree> tracked, CancellationToken cancellationToken)
    {
        var paths = folders.Tracked(tracked);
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
