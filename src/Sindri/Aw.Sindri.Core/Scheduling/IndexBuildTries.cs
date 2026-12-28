using Aw.Sindri.Core.Jobs;

namespace Aw.Sindri.Core.Scheduling;

/// <summary>Which ended jobs of the code index count as tries (issues 5680 and 6322): what the build service, the outlooks and the health words agree on.</summary>
public static class IndexBuildTries
{
    private const int FreeInterruptions = 2;

    /// <summary>
    /// The ended jobs that count as tries, newest first. A restart's end (SND-JOB-001) is no try: the next job goes on from what this one had done, so it starts no wait and no alarm (issue 5680).
    /// But a job that takes the control plane down with it ends the same way, so more than two such ends in a row all count, as the failed jobs they are.
    /// </summary>
    /// <param name="jobs">The jobs, running ones included.</param>
    /// <returns>The tries.</returns>
    public static IReadOnlyList<JobRow> Of(IEnumerable<JobRow> jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        var tries = new List<JobRow>();
        var interrupted = 0;   // how many of the last tries a restart ended
        foreach (var job in Ended(jobs).OrderByDescending(static j => j.EndedAt))
        {
            if (!Interrupted(job))
            {
                DropFree(tries, interrupted);
            }

            interrupted = Interrupted(job) ? interrupted + 1 : 0;
            tries.Add(job);
        }

        DropFree(tries, interrupted);
        return tries;
    }

    /// <summary>Whether the newest ended job is one a restart interrupted and that counts as no try, so the next one goes on (issue 6322).</summary>
    /// <param name="jobs">The jobs, running ones included.</param>
    /// <returns>True when the last build was only interrupted.</returns>
    public static bool RestartInterrupted(IReadOnlyList<JobRow> jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        return Ended(jobs).MaxBy(static j => j.EndedAt) is { } newest && Interrupted(newest) && !Of(jobs).Contains(newest);
    }

    private static IEnumerable<JobRow> Ended(IEnumerable<JobRow> jobs) => jobs.Where(static j => j.State != JobState.Running && j.EndedAt is not null);

    private static void DropFree(List<JobRow> tries, int interrupted)
    {
        if (interrupted <= FreeInterruptions)
        {
            tries.RemoveRange(tries.Count - interrupted, interrupted);
        }
    }

    private static bool Interrupted(JobRow job) => string.Equals(job.Code, SindriErrors.JobInterrupted.Code, StringComparison.Ordinal);
}
