namespace Aw.Sindri.Core.Forge;

/// <summary>Whether a base branch fails the checks a pull request fails (issue 6950).</summary>
public static class BaseBranchChecks
{
    /// <summary>
    /// The newest commit whose answer was used when the branch fails every one of the checks; null when one passes there, or has no finished run that can be read.
    /// </summary>
    /// <param name="newestFirst">The branch's commits, newest first.</param>
    /// <param name="failed">The names of the pull request's failed checks.</param>
    public static string? FailsToo(IReadOnlyList<BranchCommitChecks> newestFirst, IReadOnlySet<string> failed)
    {
        ArgumentNullException.ThrowIfNull(newestFirst);
        ArgumentNullException.ThrowIfNull(failed);

        // why: a commit with checks that were not read says nothing for certain, and what is older than it may be out of date
        var readable = newestFirst.TakeWhile(static commit => !commit.Truncated).ToList();
        var used = readable.Count;
        foreach (var name in failed)
        {
            var at = readable.FindIndex(commit => Answer(commit, name) is not null);
            if (at < 0 || Answer(readable[at], name) is false)
            {
                return null;
            }

            used = Math.Min(used, at);
        }

        return failed.Count == 0 || used == readable.Count ? null : readable[used].Sha;
    }

    // true when the commit fails the check, false when it passes it, null while it has no finished run of the name
    private static bool? Answer(BranchCommitChecks commit, string name)
    {
        // why: a check that was run again leaves its old run behind; a run that has not finished is the newest of its app
        var newest = commit.Runs
            .Where(run => string.Equals(run.Name, name, StringComparison.Ordinal))
            .GroupBy(static run => run.App, StringComparer.Ordinal)
            .Select(static app => app.OrderByDescending(static run => run.CompletedAt ?? DateTimeOffset.MaxValue).First().Conclusion)
            .ToList();
        if (newest.Exists(CheckConclusions.IsFailed))
        {
            return true;
        }

        return newest.Exists(CheckConclusions.IsUnfinished) || !newest.Exists(CheckConclusions.IsPassed) ? null : false;
    }
}
