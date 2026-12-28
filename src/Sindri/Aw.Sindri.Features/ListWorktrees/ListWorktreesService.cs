using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Worktrees;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>
/// Lists the tracked worktrees with what the disk says, then the ones nobody tracks: every other worktree git lists for the repo and each folder under its '.claude/worktrees'. A session sees only its own repo.
/// A person with no repo named sees every repo of the profile, and every repo that has a tracked worktree; a person may name each of these. Reads only.
/// Each row also carries what three other sources know (issue 5042): the folder's size from the background measure, the state of the branch's pull request from the stored PR records and the
/// live session that works in it from the collector's snapshot. None of them can fail the list or make it wait: a source with no answer leaves its field null.
/// </summary>
/// <param name="access">The caller and repo checks.</param>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="reads">The disk and git reads, each within the list's time limit, and the last background reads for a cached list.</param>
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
        var repo = named is null ? null : await Named(named, caller.Value, cancellationToken).ConfigureAwait(false);
        if (repo is { IsError: true } failed)
        {
            return failed.Error;
        }

        var others = repo is null && caller.Value.Class == CallerClass.Human ? await access.Repos(cancellationToken).ConfigureAwait(false) : [];
        var (views, unreadRepos, pendingRepos) = await Collect(repo?.Value, others, request, cancellationToken).ConfigureAwait(false);
        return new ListWorktreesResponse(await Filled(views, cancellationToken).ConfigureAwait(false), WorktreeNames.PerRepoCap, unreadRepos, pendingRepos);
    }

    // A repo of the profile; for a person also one that only a tracked worktree still names (issue 7027): the list without a name shows that tree, and the app reads it by this name before it asks to remove it.
    private async ValueTask<Result<(string Name, string Root)>> Named(string name, CallerContext caller, CancellationToken cancellationToken)
    {
        var repo = await access.Repo(name, caller, cancellationToken).ConfigureAwait(false);
        if (repo.IsSuccess || caller.Class != CallerClass.Human)
        {
            return repo;
        }

        var tracked = (await registry.List(cancellationToken).ConfigureAwait(false)).FirstOrDefault(w => string.Equals(w.Repo, name, StringComparison.Ordinal));
        return tracked is null ? repo : (tracked.Repo, tracked.RepoRoot);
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
            RemovingSince = v.RemovingSince ?? folders.RemovingSince(v),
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

    private async ValueTask<(List<WorktreeView> Views, IReadOnlyList<string>? UnreadRepos, IReadOnlyList<string>? PendingRepos)> Collect((string Name, string Root)? repo, IReadOnlyList<(string Name, string Root)> others, ListWorktreesRequest request, CancellationToken cancellationToken)
    {
        var tracked = (await registry.List(cancellationToken).ConfigureAwait(false)).Where(w => repo is not { } one || string.Equals(w.Repo, one.Name, StringComparison.Ordinal)).ToList();
        // why before the reads: a remove that ends while they run leaves a row read half deleted; it must still say so, or nothing makes a page read again
        var removing = tracked.Select(folders.RemovingSince).ToList();
        var mergedHeads = await ReadPullMap(ct => pulls.MergedHeads(tracked, ct), cancellationToken).ConfigureAwait(false);
        List<(string Name, string Root)> roots = repo is { } named ? [named] : [.. tracked.Select(static w => (Name: w.Repo, Root: w.RepoRoot)).Concat(others).Distinct()];
        var untracked = Orphans(roots, tracked, request.Cached, cancellationToken).AsTask();   // why beside the states: both share the list's limit, and neither may use it up before the other starts
        var views = request.Cached
            ? Cached(tracked, removing, mergedHeads)
            : await Fresh(tracked, removing, mergedHeads, cancellationToken).ConfigureAwait(false);
        var (orphans, unreadRepos) = await untracked.ConfigureAwait(false);
        views.AddRange(orphans);
        var shown = request.Stale ? Stale(views) : views;
        return request.Cached ? (shown, null, unreadRepos) : (shown, unreadRepos, null);   // a cached list has no time limit to miss: a repo without an answer is not listed yet
    }

    private static List<WorktreeView> Stale(List<WorktreeView> views) => [.. views.Where(static v => v.Reclaimable || v.Missing || v.NotRead || !v.Tracked)];

    // the rows from the last background reads; no git starts here
    private List<WorktreeView> Cached(List<ManagedWorktree> tracked, List<DateTimeOffset?> removing, IReadOnlyDictionary<string, string> mergedHeads) =>
    [
        .. tracked.Select((worktree, i) =>
        {
            var last = reads.Known.Read(worktree, mergedHeads.GetValueOrDefault(worktree.Ref));
            return WorktreeAccess.View(worktree, last?.State ?? WorktreeState.Unread) with { RemovingSince = removing[i], ReadAt = last?.At, Pending = last is null };
        }),
    ];

    private async ValueTask<List<WorktreeView>> Fresh(List<ManagedWorktree> tracked, List<DateTimeOffset?> removing, IReadOnlyDictionary<string, string> mergedHeads, CancellationToken cancellationToken)
    {
        var states = await reads.States(tracked, mergedHeads, cancellationToken).ConfigureAwait(false);
        Remember(tracked, states);
        return [.. tracked.Select((worktree, i) => WorktreeAccess.View(worktree, states[i]) with { RemovingSince = removing[i] })];
    }

    // a fresh read is remembered, so a later cached list does not fall back to an older one
    private void Remember(List<ManagedWorktree> tracked, WorktreeState[] states)
    {
        foreach (var (worktree, state) in tracked.Zip(states).Where(static p => !p.Second.NotRead))
        {
            reads.Known.Store(worktree, state);
        }
    }

    private async ValueTask<(List<WorktreeView> Views, IReadOnlyList<string>? UnreadRepos)> Orphans(List<(string Name, string Root)> roots, List<ManagedWorktree> tracked, bool cached, CancellationToken cancellationToken)
    {
        var paths = folders.Tracked(tracked);
        var views = new List<WorktreeView>();
        var seen = new HashSet<string>(StringComparer.Ordinal);   // why: the records of one repo can name its checkout by two paths (the real one and a link), and each is scanned (issue 5446)
        var unread = new HashSet<string>(StringComparer.Ordinal);
        var found = cached
            ? [.. roots.Select(r => reads.Known.Untracked(r.Root, paths))]
            : await Task.WhenAll(roots.Select(r => reads.Untracked(r.Root, paths, cancellationToken).AsTask())).ConfigureAwait(false);
        foreach (var ((name, _), orphans) in roots.Zip(found))
        {
            if (orphans is null)
            {
                _ = unread.Add(name);
                continue;
            }

            foreach (var orphan in orphans.Where(o => seen.Add(o.Path)))
            {
                views.Add(new WorktreeView(WorktreeId: null, orphan.Path, name, orphan.Branch, string.Empty, Reclaimable: false, Tracked: false, Dirty: false, Merged: false, Missing: false, WorkflowTree.OwnerOf(orphan.Branch)) { Kept = folders.Kept(orphan.Path) });
            }
        }

        return (views, unread.Count == 0 ? null : [.. unread.Order(StringComparer.Ordinal)]);
    }
}
