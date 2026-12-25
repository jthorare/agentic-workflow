namespace Aw.Sindri.Core.Launch;

/// <summary>The sum of the waits 'heavy' recorded for one worktree, and what a step's time limit gets back for them.</summary>
public static class SlotWaits
{
    /// <summary>The waited time of <paramref name="worktree"/> inside the span; waits that overlap count once.</summary>
    /// <param name="finished">Lines of 'heavy-waited.log': 'since until cwd', the times in Unix seconds. A line that can't be read is skipped.</param>
    /// <param name="waiting">The jobs that wait now: when each began, and its folder.</param>
    /// <param name="worktree">The step's worktree.</param>
    /// <param name="since">The start of the span.</param>
    /// <param name="now">The end of the span.</param>
    /// <returns>The time.</returns>
    public static TimeSpan Waited(IEnumerable<string> finished, IEnumerable<(DateTimeOffset Since, string Folder)> waiting, string worktree, DateTimeOffset since, DateTimeOffset now) =>
        throw new NotSupportedException();

    /// <summary>What to add to a step's clock: the waited time, at most the limit itself in all, less what was added before.</summary>
    /// <param name="waited">Everything the step's jobs waited so far.</param>
    /// <param name="limit">The step's time limit.</param>
    /// <param name="added">What was added before.</param>
    /// <returns>The time to add; zero when there is none.</returns>
    public static TimeSpan Extra(TimeSpan waited, TimeSpan limit, TimeSpan added) => throw new NotSupportedException();
}
