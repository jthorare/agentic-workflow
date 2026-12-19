using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.Worktrees;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The reading half of the collision radar (#5511 PR 4): picks the active worktrees, looks at the <see cref="MaxChecksPerTick"/> checked longest ago, and keeps each one's changed files in <see cref="WorktreeChangeCache"/>.
/// A tree whose row is reclaimable or whose folder is gone is left out. A tree whose stamp (HEAD commit, folder time and index time) is the same as last time is not read again, except every <see cref="MaxAge"/>, because an edit
/// inside a nested file git already tracks moves none of them: such an edit is seen within <see cref="MaxAge"/> (1 minute), not at once. A tree git can't read is skipped and keeps its last scan.
/// </summary>
/// <param name="registry">The worktrees Sindri made.</param>
/// <param name="views">The tracked rows, for the reclaimable ones.</param>
/// <param name="inspector">Whether a folder is still there.</param>
/// <param name="changes">Reads a tree's changed files.</param>
/// <param name="cache">What the last passes read.</param>
/// <param name="log">Where a skipped tree is named.</param>
internal sealed partial class WorktreeScanner(IWorktreeRegistry registry, IViewReader views, IWorktreeInspector inspector, IWorktreeChanges changes, WorktreeChangeCache cache, ILogger<WorktreeScanner> log)
{
    /// <summary>The most trees one pass looks at (the packet's per-tick cap).</summary>
    internal const int MaxChecksPerTick = 5;

    /// <summary>How long a scan is trusted when the stamp did not move.</summary>
    internal static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(1);

    /// <summary>Refreshes the cache for one tick.</summary>
    /// <param name="now">The tick's time.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The active worktrees, scanned or not.</returns>
    public async ValueTask<IReadOnlyList<ManagedWorktree>> Refresh(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var active = await Active(cancellationToken).ConfigureAwait(false);
        cache.Retain(active.Select(static w => w.Ref).ToHashSet(StringComparer.Ordinal));
        foreach (var tree in active.OrderBy(w => cache.Get(w.Ref)?.CheckedAt ?? DateTimeOffset.MinValue).ThenBy(static w => w.Ref, StringComparer.Ordinal).Take(MaxChecksPerTick))
        {
            await Look(tree, now, cancellationToken).ConfigureAwait(false);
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

    private async ValueTask Look(ManagedWorktree tree, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var before = cache.Get(tree.Ref);
        if (await changes.Fingerprint(tree.Path, cancellationToken).ConfigureAwait(false) is not { } stamp)
        {
            Skipped(log, tree.Path, "its HEAD can't be read");
            Unread(tree, before, now);
            return;
        }

        if (before is not null && string.Equals(before.Fingerprint, stamp, StringComparison.Ordinal) && now - before.InspectedAt < MaxAge)
        {
            cache.Put(before with { CheckedAt = now });
            return;
        }

        var read = await changes.Changed(tree.Path, tree.BaseCommit, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            Skipped(log, tree.Path, read.Error.Message);
            Unread(tree, before, now);
            return;
        }

        cache.Put(new WorktreeScan(tree.Ref, tree.RepoRoot, tree.Path, tree.Branch, stamp, now, now, read.Value ?? []));
    }

    // why: a failed look still counts as a check, so the tree goes to the back of the line and can't take a slot of every tick. The old scan stays; a tree never read gets an empty one that the next good stamp replaces
    private void Unread(ManagedWorktree tree, WorktreeScan? before, DateTimeOffset now) =>
        cache.Put(before is null
            ? new WorktreeScan(tree.Ref, tree.RepoRoot, tree.Path, tree.Branch, Fingerprint: string.Empty, DateTimeOffset.MinValue, now, [])
            : before with { CheckedAt = now });

    [LoggerMessage(Level = LogLevel.Warning, Message = "worktree-collision-radar skipped {Path}: {Reason}")]
    private static partial void Skipped(ILogger log, string path, string reason);
}
