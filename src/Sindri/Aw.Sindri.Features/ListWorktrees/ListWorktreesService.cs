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
/// <param name="reads">The disk and git reads, each within the list's time limit.</param>
/// <param name="sizes">The measured folder sizes; a read never walks a folder.</param>
/// <param name="pulls">The PR state of each worktree's branch, from stored records.</param>
/// <param name="folders">The folders' real paths and the live session in each.</param>
/// <param name="logger">Where a PR read that threw is logged.</param>
internal sealed partial class ListWorktreesService(
    WorktreeAccess access, IWorktreeRegistry registry, WorktreeReads reads, IWorktreeSizes sizes, IWorktreePulls pulls, WorktreeFolders folders, ILogger<ListWorktreesService> logger)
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

        var (views, untrackedNotRead) = await Collect(repo?.Value, request, cancellationToken).ConfigureAwait(false);
        return new ListWorktreesResponse(await Filled(views, cancellationToken).ConfigureAwait(false), WorktreeNames.PerRepoCap, untrackedNotRead);
    }

    // the three fields the registry and git don't know: each from its own source, null when the source has nothing
    private async ValueTask<List<WorktreeView>> Filled(List<WorktreeView> views, CancellationToken cancellationToken)
    {
        var states = await ReadPullMap(ct => pulls.States(views, ct), cancellationToken).ConfigureAwait(false);
        var live = folders.Sessions(views);
        return [.. views.Select(v => v with
        {
            DiskBytes = v.Missing ? null : sizes.Read(v.Path),
            PrState = states.GetValueOrDefault(v.Path),
            Session = live.GetValueOrDefault(v.Path),
            RemovingSince = folders.RemovingSince(v),
        })];
    }

    private async ValueTask<IReadOnlyDictionary<string, string>> ReadPullMap(
        Func<CancellationToken, ValueTask<IReadOnlyDictionary<string, string>>> read,
        CancellationToken cancellationToken)
    {
        try
        {
            return await read(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException && !cancellationToken.IsCancellationRequested)   // boundary: a PR read that throws costs PR metadata, never the list
        {
            LogNoPrStates(logger, e.GetType().Name, e.Message);
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The worktree list has no PR states: the read threw {Type}: {Detail}")]
    private static partial void LogNoPrStates(ILogger logger, string type, string detail);

    private async ValueTask<(List<WorktreeView> Views, IReadOnlyList<string> UntrackedNotRead)> Collect((string Name, string Root)? repo, ListWorktreesRequest request, CancellationToken cancellationToken)
    {
        var tracked = (await registry.List(cancellationToken).ConfigureAwait(false)).Where(w => repo is not { } one || string.Equals(w.Repo, one.Name, StringComparison.Ordinal)).ToList();
        List<(string Name, string Root)> roots = repo is { } named ? [named] : [.. tracked.Select(static w => (Name: w.Repo, Root: w.RepoRoot)).Distinct()];
        var (asked, askedRoots) = Asked(request, tracked, roots);
        var mergedHeads = await ReadPullMap(ct => pulls.MergedHeads(asked, ct), cancellationToken).ConfigureAwait(false);
        var untracked = Orphans(askedRoots, tracked, cancellationToken).AsTask();   // why beside the states: both share the list's limit, and neither may use it up before the other starts
        var states = await reads.States(asked, mergedHeads, cancellationToken).ConfigureAwait(false);
        var (orphans, missing) = await untracked.ConfigureAwait(false);
        var views = asked.Select((worktree, i) => WorktreeAccess.View(worktree, states[i])).ToList();
        views.AddRange(orphans);
        return (request.Stale ? [.. views.Where(static v => v.Reclaimable || v.Missing || v.NotRead || !v.Tracked)] : views, missing);
    }

    // a second try reads only what it names (issue 5497): these trees, and the untracked ones of these repos
    private static (List<ManagedWorktree> Tracked, List<(string Name, string Root)> Roots) Asked(ListWorktreesRequest request, List<ManagedWorktree> tracked, List<(string Name, string Root)> roots) =>
        request is { Ids: null, UntrackedOf: null }
            ? (tracked, roots)
            : ([.. tracked.Where(w => request.Ids?.Contains(w.Ref, StringComparer.Ordinal) == true)], [.. roots.Where(r => request.UntrackedOf?.Contains(r.Name, StringComparer.Ordinal) == true)]);

    // the untracked trees, and the repos whose ones are missing because git did not name them in time
    private async ValueTask<(List<WorktreeView> Views, IReadOnlyList<string> Missing)> Orphans(List<(string Name, string Root)> roots, List<ManagedWorktree> tracked, CancellationToken cancellationToken)
    {
        var paths = folders.Tracked(tracked);
        var views = new List<WorktreeView>();
        var seen = new HashSet<string>(StringComparer.Ordinal);   // why: the records of one repo can name its checkout by two paths (the real one and a link), and each is scanned (issue 5446)
        var found = await Task.WhenAll(roots.Select(r => reads.Untracked(r.Root, paths, cancellationToken).AsTask())).ConfigureAwait(false);
        foreach (var ((name, _), orphans) in roots.Zip(found))
        {
            foreach (var orphan in (orphans ?? []).Where(o => seen.Add(o.Path)))
            {
                views.Add(new WorktreeView(WorktreeId: null, orphan.Path, name, orphan.Branch, string.Empty, Reclaimable: false, Tracked: false, Dirty: false, Merged: false, Missing: false, string.Empty));
            }
        }

        return (views, [.. roots.Zip(found).Where(static r => r.Second is null).Select(static r => r.First.Name).Distinct(StringComparer.Ordinal)]);
    }
}
