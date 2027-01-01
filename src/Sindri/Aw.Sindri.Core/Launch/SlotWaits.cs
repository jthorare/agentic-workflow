using System.Globalization;

namespace Aw.Sindri.Core.Launch;

/// <summary>The sum of the waits 'heavy' recorded for one worktree, and what a step's time limit gets back for them.</summary>
public static class SlotWaits
{
    /// <summary>The waited time of <paramref name="worktree"/> inside the span; waits that overlap count once.</summary>
    /// <param name="finished">Lines of 'heavy-waited.log': 'since until cwd', the times in Unix seconds, then a tab and the slot pool, a tab and the kind of command. A line that can't be read is skipped.</param>
    /// <param name="waiting">The jobs that wait now: when each began, and its folder.</param>
    /// <param name="worktree">The step's worktree.</param>
    /// <param name="since">The start of the span.</param>
    /// <param name="now">The end of the span.</param>
    /// <returns>The time.</returns>
    public static TimeSpan Waited(IEnumerable<string> finished, IEnumerable<(DateTimeOffset Since, string Folder)> waiting, string worktree, DateTimeOffset since, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(finished);
        ArgumentNullException.ThrowIfNull(waiting);
        ArgumentNullException.ThrowIfNull(worktree);
        var spans = finished.Select(Read).OfType<(DateTimeOffset Since, DateTimeOffset Until, string Folder)>()
            .Concat(waiting.Select(w => (w.Since, Until: now, w.Folder)))
            .Where(w => Inside(w.Folder, worktree))
            .OrderBy(static w => w.Since);
        var total = TimeSpan.Zero;
        var counted = since;
        foreach (var (start, end, _) in spans)
        {
            var from = start > counted ? start : counted;
            var until = end < now ? end : now;
            if (until > from)
            {
                total += until - from;
                counted = until;
            }
        }

        return total;
    }

    /// <summary>Since when a job run from inside <paramref name="worktree"/> waits for a slot now: the oldest of them.</summary>
    /// <param name="waiting">The jobs that wait now: when each began, and its folder.</param>
    /// <param name="worktree">The step's worktree.</param>
    /// <returns>The time, or null when no job of the worktree waits.</returns>
    public static DateTimeOffset? WaitingSince(IEnumerable<(DateTimeOffset Since, string Folder)> waiting, string worktree)
    {
        ArgumentNullException.ThrowIfNull(waiting);
        ArgumentNullException.ThrowIfNull(worktree);
        var mine = waiting.Where(w => Inside(w.Folder, worktree)).Select(static w => w.Since).ToList();
        return mine.Count == 0 ? null : mine.Min();
    }

    private static bool Inside(string folder, string worktree) =>
        string.Equals(folder, worktree, StringComparison.Ordinal) || folder.StartsWith(worktree + "/", StringComparison.Ordinal);

    /// <summary>What to add to a step's clock: the waited time, at most the limit itself in all, less what was added before.</summary>
    /// <param name="waited">Everything the step's jobs waited so far.</param>
    /// <param name="limit">The step's time limit.</param>
    /// <param name="added">What was added before.</param>
    /// <returns>The time to add; zero when there is none.</returns>
    public static TimeSpan Extra(TimeSpan waited, TimeSpan limit, TimeSpan added)
    {
        var extra = (waited < limit ? waited : limit) - added;
        return extra > TimeSpan.Zero ? extra : TimeSpan.Zero;
    }

    // 'since until folder'; the folder may hold spaces. What follows a tab is for the trend report. Null for a line that is not that.
    private static (DateTimeOffset Since, DateTimeOffset Until, string Folder)? Read(string line)
    {
        var parts = line.Split('\t', 2)[0].Split(' ', 3);
        return parts.Length == 3
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var since)
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var until)
            && since < 100_000_000_000 && until < 100_000_000_000
                ? (DateTimeOffset.FromUnixTimeSeconds(since), DateTimeOffset.FromUnixTimeSeconds(until), parts[2])
                : null;
    }
}
