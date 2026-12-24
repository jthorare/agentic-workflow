using System.Text.Json;
using Aw.CodeIndex.Core.Values;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Jobs;
using IndexRepoHead = Aw.CodeIndex.Core.Model.RepoHead;

namespace Aw.Sindri.Features.CodeIndexJobs;

/// <summary>What the code index service, the outlooks and the build job agree on: the job's kind, its per-repo key and how to read a finished job's result.</summary>
internal static class IndexJobs
{
    internal static JobKind BuildKind { get; } = JobKind.From("BuildCodeIndex");

    internal static JobKind EmbedKind { get; } = JobKind.From("EmbedCodeIndex");

    /// <summary>'embed:&lt;repo&gt;' (lower case, like <see cref="KeyOf"/>).</summary>
    internal static JobKey EmbedKeyOf(string repo) => JobKey.From("embed:" + repo.ToLowerInvariant());

    internal static bool IsEmbedOf(JobRow job, string repo) => job.Kind == EmbedKind && job.Key == EmbedKeyOf(repo);

    /// <summary>The result's 'embedded' count, or null when the job has no readable result.</summary>
    internal static int? EmbeddedOf(JobRow job) =>
        job.Result is { ValueKind: JsonValueKind.Object } result
        && result.EnumerateObject().FirstOrDefault(static p => string.Equals(p.Name, "embedded", StringComparison.OrdinalIgnoreCase)) is { Value: { ValueKind: JsonValueKind.Number } count }
        && count.TryGetInt32(out var embedded)
            ? embedded
            : null;

    /// <summary>'index:&lt;repo&gt;' (a job key is lower case, so two repos that differ only by case share a key).</summary>
    internal static JobKey KeyOf(string repo) => JobKey.From("index:" + repo.ToLowerInvariant());

    internal static bool IsOf(JobRow job, string repo) => job.Kind == BuildKind && job.Key == KeyOf(repo);

    /// <summary>The result's outcome word, or null when the job has no readable result (failed, cancelled, running).</summary>
    internal static string? OutcomeOf(JobRow job) =>
        job.Result is { ValueKind: JsonValueKind.Object } result
        && result.EnumerateObject().FirstOrDefault(static p => string.Equals(p.Name, "outcome", StringComparison.OrdinalIgnoreCase)) is { Value.ValueKind: JsonValueKind.String } outcome
            ? outcome.Value.GetString()
            : null;

    /// <summary>
    /// The ended jobs that count as tries, newest first. A restart's end (SND-JOB-001) is no try: the next job goes on from what this one had done, so it starts no wait and no alarm (issue 5680).
    /// But a job that takes the control plane down with it ends the same way, so more than <see cref="FreeInterruptions"/> such ends in a row all count, as the failed jobs they are.
    /// </summary>
    internal static List<JobRow> Tries(IEnumerable<JobRow> jobs)
    {
        var tries = new List<JobRow>();
        var interrupted = 0;   // how many of the last tries a restart ended
        foreach (var job in jobs.Where(static j => j.State != JobState.Running && j.EndedAt is not null).OrderByDescending(static j => j.EndedAt))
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
    internal static bool RestartInterrupted(IReadOnlyList<JobRow> jobs) =>
        jobs.Where(static j => j.State != JobState.Running && j.EndedAt is not null).MaxBy(static j => j.EndedAt) is { } newest
        && Interrupted(newest) && !Tries(jobs).Contains(newest);

    private const int FreeInterruptions = 2;

    private static void DropFree(List<JobRow> tries, int interrupted)
    {
        if (interrupted <= FreeInterruptions)
        {
            tries.RemoveRange(tries.Count - interrupted, interrupted);
        }
    }

    private static bool Interrupted(JobRow job) => string.Equals(job.Code, SindriErrors.JobInterrupted.Code, StringComparison.Ordinal);

    internal static bool Published(JobRow job) => job.State == JobState.Succeeded && OutcomeOf(job) == "published";

    /// <summary>
    /// The commit a build indexes: the default branch's tip (the checkout isn't touched, #3181), else the head on the default branch; null when git reads neither. The index answers for main, not the
    /// checkout, so the same commit decides on and off the default branch and a branch switch never alternates builds (#5614). The service that starts a build and the build itself both ask this.
    /// </summary>
    internal static CommitSha? BuildCommit(IndexRepoHead head) =>
        head.Head is null ? null : head.DefaultTip ?? (head.OnDefaultBranch ? head.Head : null);
}
