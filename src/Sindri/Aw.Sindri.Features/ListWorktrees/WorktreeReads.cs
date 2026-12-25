using Aw.Sindri.Core.Worktrees;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>
/// The list's reads of the disk and git: the state of each tracked tree and the trees of a repo nobody tracks. Each read has the time limit of <see cref="WorktreeReadLimits"/> and a few trees are read at
/// a time (issue 5497), so a git that doesn't answer in one tree costs the list that limit once. Each repo has its own share of those places, so the trees of one repo never wait for another's. All reads of one list share a second limit, so trees that don't answer never add up: a read that starts after it is not made. A tree that was not read in time is <see cref="WorktreeState.Unread"/>: listed, and counted as having changes.
/// </summary>
/// <param name="inspector">The disk and git reads.</param>
/// <param name="limits">How long one tree may take and how many are read at a time.</param>
/// <param name="clock">Times the limit.</param>
/// <param name="known">The last background reads; a list from memory serves these and starts no git.</param>
/// <param name="logger">Where a read that ran out of time is logged.</param>
internal sealed partial class WorktreeReads(IWorktreeInspector inspector, WorktreeReadLimits limits, TimeProvider clock, IWorktreeStates known, ILogger<WorktreeReads> logger)
{
    /// <summary>The last background reads, for a list from memory (issue 6005).</summary>
    internal IWorktreeStates Known { get; } = known;

    private readonly long _started = clock.GetTimestamp();   // why: one instance per list call, so the whole list's limit runs from here

    /// <summary>The state of each of <paramref name="tracked"/>, in its order.</summary>
    /// <param name="tracked">The records.</param>
    /// <param name="mergedHeads">The merged PR head commit of a record, by its id.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>One state a record; <see cref="WorktreeState.Unread"/> for a tree that took longer than the limit.</returns>
    internal async ValueTask<WorktreeState[]> States(IReadOnlyList<ManagedWorktree> tracked, IReadOnlyDictionary<string, string> mergedHeads, CancellationToken cancellationToken)
    {
        var states = new WorktreeState[tracked.Count];
        var repos = Enumerable.Range(0, tracked.Count).GroupBy(i => tracked[i].Repo, StringComparer.Ordinal).ToList();
        var each = repos.Count <= 1 ? limits.Parallel : Math.Max(2, limits.Parallel / repos.Count);   // why a share a repo: the stuck trees of one repo must not hold every place while the trees of another wait
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, each), CancellationToken = cancellationToken };
        await Task.WhenAll(repos.Select(repo => Parallel.ForEachAsync(repo, options, async (i, token) =>
        {
            var worktree = tracked[i];
            var read = await InTime(t => WorktreeMergedHead.Inspect(inspector, worktree, mergedHeads.GetValueOrDefault(worktree.Ref), t).AsTask(), token).ConfigureAwait(false);
            if (read is null)
            {
                LogNotRead(logger, worktree.Path, limits.PerTree.TotalSeconds, limits.Whole.TotalSeconds);
            }

            states[i] = read ?? WorktreeState.Unread;
        }))).ConfigureAwait(false);
        return states;
    }

    /// <summary>The trees of the repo at <paramref name="repoRoot"/> that are not in <paramref name="tracked"/>.</summary>
    /// <param name="repoRoot">The repo's main checkout.</param>
    /// <param name="tracked">The paths the registry tracks.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Each one's path and branch; null when git did not list the repo's trees in time.</returns>
    internal async ValueTask<IReadOnlyList<UntrackedWorktree>?> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken)
    {
        var read = await InTime(t => inspector.Untracked(repoRoot, tracked, t).AsTask(), cancellationToken).ConfigureAwait(false);
        if (read is null)
        {
            LogNotRead(logger, repoRoot, limits.PerTree.TotalSeconds, limits.Whole.TotalSeconds);
        }

        return read;
    }

    // the read's answer, or null once the limit is over; the read is cancelled then (which ends its git), and whatever it does after that is not waited for
    private async Task<T?> InTime<T>(Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken)
        where T : class
    {
        var left = limits.Whole - clock.GetElapsedTime(_started);
        if (left <= TimeSpan.Zero)
        {
            return null;
        }

        using var late = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var reading = Task.Run(() => read(late.Token), cancellationToken);   // why: a read that blocks before its first await must not hold the limit's clock
        try
        {
            return await reading.WaitAsync(left < limits.PerTree ? left : limits.PerTree, clock, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            await late.CancelAsync().ConfigureAwait(false);
            _ = reading.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);   // why: nobody awaits it any more, so its failure is looked at here
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The worktree list did not read {Path} in time ({Seconds} s a tree, {Whole} s for the whole list)")]
    private static partial void LogNotRead(ILogger logger, string path, double seconds, double whole);
}
