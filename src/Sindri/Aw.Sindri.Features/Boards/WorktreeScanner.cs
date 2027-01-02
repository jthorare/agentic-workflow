using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The reading half of the collision radar (#5511 PR 4): picks the active worktrees and keeps each one's changed files in <see cref="WorktreeChangeCache"/>. A tree whose row is reclaimable or whose folder is gone is left out.
/// Every tick it takes each tree's stamp (HEAD commit, folder time and index time: a rev-parse and two stat calls, no status). It runs the costly read (<c language="text">git diff</c> and <c language="text">git status</c>, about 0.8 s on a
/// 26.7k-file repo) only for a tree whose stamp moved or that was never read, and at most <see cref="MaxChecksPerTick"/> reads per tick, moved stamps first. A tree with an unchanged stamp is not read by age alone, except as a slow safety net:
/// after <see cref="MaxAge"/> (10 minutes) plus a fixed per-tree offset, so the safety reads spread over the window instead of landing on one tick. An edit inside a nested file git already tracks moves no part of the stamp,
/// so it is seen at the next safety read. A tree git can't read is skipped and keeps its last scan.
/// </summary>
/// <param name="registry">The worktrees Sindri made.</param>
/// <param name="views">The tracked rows, for the reclaimable ones.</param>
/// <param name="inspector">Whether a folder is still there.</param>
/// <param name="changes">Reads a tree's changed files.</param>
/// <param name="cache">What the last passes read.</param>
/// <param name="log">Where a skipped tree is named, once per reason until it is read again.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class WorktreeScanner(IWorktreeRegistry registry, IBoardViewReader views, IWorktreeInspector inspector,
    IWorktreeChanges changes, WorktreeChangeCache cache, ILogger<WorktreeScanner> log)
{
    /// <summary>The most trees one pass looks at (the packet's per-tick cap).</summary>
    internal const int MaxChecksPerTick = 5;

    /// <summary>How long a scan is trusted when the stamp did not move; each tree's safety read comes due after this plus its <see cref="DueOffset"/>.</summary>
    internal static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);

    /// <summary>The per-tree delay added to <see cref="MaxAge"/>, from 0 up to <see cref="MaxAge"/>, the same for a tree in every process (an FNV-1a hash of its id), so the safety reads of trees scanned together spread out.</summary>
    /// <param name="worktree">The worktree id.</param>
    /// <returns>The offset.</returns>
    internal static TimeSpan DueOffset(string worktree)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        var hash = 2166136261u;
        foreach (var c in worktree)
        {
            hash = unchecked((hash ^ c) * 16777619u);
        }

        return TimeSpan.FromTicks(hash % MaxAge.Ticks);
    }

    /// <summary>Refreshes the cache for one tick.</summary>
    /// <param name="now">The tick's time.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The active worktrees, scanned or not.</returns>
    public async ValueTask<IReadOnlyList<ManagedWorktree>> Refresh(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var active = await Active(cancellationToken).ConfigureAwait(false);
        cache.Retain(active.Select(static w => w.Ref).ToHashSet(StringComparer.Ordinal));
        var stamped = new List<(ManagedWorktree Tree, WorktreeScan? Before, string Stamp)>();
        foreach (var tree in active)
        {
            var before = cache.Get(tree.Ref);
            if (await changes.Fingerprint(tree.Path, cancellationToken).ConfigureAwait(false) is { } stamp)
            {
                stamped.Add((tree, before, stamp));
            }
            else
            {
                Skip(tree, "its HEAD can't be read");
                Unread(tree, before, now);
            }
        }

        foreach (var (tree, before, stamp) in Due(stamped, now).Take(MaxChecksPerTick))
        {
            await Read(tree, before, stamp, now, cancellationToken).ConfigureAwait(false);
        }

        return active;
    }

    private async ValueTask<IReadOnlyList<ManagedWorktree>> Active(CancellationToken cancellationToken)
    {
        if (await registry.Known(cancellationToken).ConfigureAwait(false) is not { } known)
        {
            return [];
        }

        var rows = await views.List<WorktreeRow>(ViewNames.Worktrees, cancellationToken).ConfigureAwait(false);
        var reclaimable = rows.IsError ? [] : rows.Value.Where(static r => r.Reclaimable).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        return [.. known.Where(w => WorktreeId.TryFrom(w.Ref, out _) && !reclaimable.Contains(w.Ref) && inspector.FolderExists(w.Path))];
    }

    // moved or never-read stamps first (the one checked longest ago first), then safety reads by the time they came due
    private static IEnumerable<(ManagedWorktree Tree, WorktreeScan? Before, string Stamp)> Due(List<(ManagedWorktree Tree, WorktreeScan? Before, string Stamp)> stamped, DateTimeOffset now)
    {
        var moved = stamped.Where(static t => t.Before is null || !string.Equals(t.Before.Fingerprint, t.Stamp, StringComparison.Ordinal))
            .OrderBy(static t => t.Before?.CheckedAt ?? DateTimeOffset.MinValue).ThenBy(static t => t.Tree.Ref, StringComparer.Ordinal);
        var safety = stamped.Where(static t => t.Before is not null && string.Equals(t.Before.Fingerprint, t.Stamp, StringComparison.Ordinal))
            .Select(static t => (Item: t, At: (t.Before?.InspectedAt ?? DateTimeOffset.MaxValue) + MaxAge + DueOffset(t.Tree.Ref)))
            .Where(t => t.At <= now).OrderBy(static t => t.At).ThenBy(static t => t.Item.Tree.Ref, StringComparer.Ordinal).Select(static t => t.Item);
        return moved.Concat(safety);
    }

    private async ValueTask Read(ManagedWorktree tree, WorktreeScan? before, string stamp, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var read = await changes.Changed(tree.Path, tree.BaseCommit, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            Skip(tree, read.Error.Message);
            Failed(tree, before, stamp, now);
            return;
        }

        cache.Put(new WorktreeScan(tree.Ref, tree.RepoRoot, tree.Path, tree.Branch, stamp, now, now, read.Value ?? []));
        cache.Readable(tree.Ref);
    }

    // why: a tree git can't read stays that way for days, and a line every 30 s for each filled the log (#5742). Said once per reason, and again after a good read
    private void Skip(ManagedWorktree tree, string reason)
    {
        if (cache.NewSkip(tree.Ref, reason))
        {
            Skipped(log, tree.Path, reason);
        }
    }

    // why: a read that fails with a good stamp is not tried again until the stamp moves or the safety read comes due (10 to 20 minutes), so a tree git can't read never takes a slot of every tick. The old files stay
    private void Failed(ManagedWorktree tree, WorktreeScan? before, string stamp, DateTimeOffset now) =>
        cache.Put(new WorktreeScan(tree.Ref, tree.RepoRoot, tree.Path, tree.Branch, stamp, now, now, before?.Files ?? []));

    // why: a failed look still counts as a check, so the tree goes to the back of the line and can't take a slot of every tick. The old scan stays; a tree never read gets an empty one that the next good stamp replaces
    private void Unread(ManagedWorktree tree, WorktreeScan? before, DateTimeOffset now) =>
        cache.Put(before is null
            ? new WorktreeScan(tree.Ref, tree.RepoRoot, tree.Path, tree.Branch, Fingerprint: string.Empty, DateTimeOffset.MinValue, now, [])
            : before with { CheckedAt = now });

    [LoggerMessage(Level = LogLevel.Warning, Message = "worktree-collision-radar skipped {Path}: {Reason}")]
    private static partial void Skipped(ILogger log, string path, string reason);
}
