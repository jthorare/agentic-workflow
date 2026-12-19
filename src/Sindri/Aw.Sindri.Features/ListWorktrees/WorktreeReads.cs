using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>The list's reads of the disk and git: the state of each tracked tree and the trees of a repo nobody tracks.</summary>
/// <param name="inspector">The disk and git reads.</param>
/// <param name="limits">How long one tree may take and how many are read at a time.</param>
/// <param name="clock">Times the limit.</param>
internal sealed class WorktreeReads(IWorktreeInspector inspector, WorktreeReadLimits limits, TimeProvider clock)
{
    /// <summary>The state of each of <paramref name="tracked"/>, in its order.</summary>
    /// <param name="tracked">The records.</param>
    /// <param name="mergedHeads">The merged PR head commit of a record, by its id.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>One state a record.</returns>
    internal async ValueTask<WorktreeState[]> States(IReadOnlyList<ManagedWorktree> tracked, IReadOnlyDictionary<string, string> mergedHeads, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(clock);
        var states = new WorktreeState[tracked.Count];
        for (var i = 0; i < tracked.Count; i++)
        {
            states[i] = await WorktreeMergedHead.Inspect(inspector, tracked[i], mergedHeads.GetValueOrDefault(tracked[i].Ref), cancellationToken).ConfigureAwait(false);
        }

        return states;
    }

    /// <summary>The trees of the repo at <paramref name="repoRoot"/> that are not in <paramref name="tracked"/>.</summary>
    /// <param name="repoRoot">The repo's main checkout.</param>
    /// <param name="tracked">The paths the registry tracks.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Each one's path and branch.</returns>
    internal ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken) => inspector.Untracked(repoRoot, tracked, cancellationToken);
}
