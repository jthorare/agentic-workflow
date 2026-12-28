using System.Globalization;
using Aw.Meta.Core.Github;

namespace Aw.Meta.Core.Gate;

/// <summary>Whether GitHub has a finished verdict on a head, for gate.localFallback.</summary>
public static class CiStanding
{
    /// <summary>What ci.yml puts in a check's name when a draft run skipped the long jobs.</summary>
    public const string DraftMarker = "(skipped: draft)";

    /// <summary>Why the checks are no verdict, or null when they are one: something that ran is red or cancelled, or everything is finished and green.</summary>
    /// <param name="checks">The checks at the head, open workflow runs included.</param>
    /// <param name="notStarted">The check run ids of failed checks GitHub refused to start (quota or billing).</param>
    /// <returns>The reason, or null.</returns>
    public static string? NoVerdict(IReadOnlyList<RequiredCheck> checks, IReadOnlySet<long> notStarted)
    {
        ArgumentNullException.ThrowIfNull(checks);
        ArgumentNullException.ThrowIfNull(notStarted);
        checks = Current(checks);
        var refused = Refused(checks, notStarted);
        if (Red(checks, refused))
        {
            return null;
        }

        if (refused.Count > 0)
        {
            return "GitHub did not start " + string.Join(", ", refused.Select(check => check.Name).Distinct(StringComparer.Ordinal));
        }

        var pending = checks.Where(check => Bucket(check, "pending")).Select(check => check.Name).ToList();
        if (pending.Count > 0)
        {
            return "pending: " + string.Join(", ", pending);
        }

        if (checks.Any(SkippedForDraft))
        {
            return "the only run skipped the long jobs for a draft";
        }

        return checks.Any(check => Bucket(check, "pass")) ? null : "no check has passed or failed on this head";
    }

    // The failed checks that never ran: a job GitHub refused, by its own id, and the workflow run that job belongs to. A name
    // is never enough: a push and a pull_request run both have a "build". A cancelled check is never excused.
    private static List<RequiredCheck> Refused(IReadOnlyList<RequiredCheck> checks, IReadOnlySet<long> notStarted)
    {
        var failed = checks.Where(check => Bucket(check, "fail")).ToList();
        var jobs = failed.Where(check => Number(check.Link, "job") is { } job && notStarted.Contains(job)).ToList();
        var runs = jobs.Select(check => Number(check.Link, "runs")).OfType<long>().ToHashSet();
        var workflows = failed.Where(check => check.Name.StartsWith("workflow ", StringComparison.Ordinal)
            && Number(check.Link, "job") is null && Number(check.Link, "runs") is { } run && runs.Contains(run));
        return [.. jobs, .. workflows];
    }

    // The number after a segment of the link's path.
    private static long? Number(string link, string segment)
    {
        var parts = link.Split('/', '?', '#');
        var at = Array.LastIndexOf(parts, segment);
        return at >= 0 && at + 1 < parts.Length && long.TryParse(parts[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    // Whether something that ran is red or cancelled.
    private static bool Red(IReadOnlyList<RequiredCheck> checks, List<RequiredCheck> refused) =>
        checks.Any(check => (Bucket(check, "fail") || Bucket(check, "cancel")) && !SkippedForDraft(check) && !refused.Contains(check));

    /// <summary>Whether a check is the result of a run that skipped the long jobs for a draft.</summary>
    /// <param name="check">The check.</param>
    /// <returns>Whether its name carries <see cref="DraftMarker"/>.</returns>
    public static bool SkippedForDraft(RequiredCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        return check.Name.EndsWith(DraftMarker, StringComparison.Ordinal);
    }

    // A draft run's result stays listed on the head after ready_for_review, under its own name. Once the full run's check of
    // the plain name is there, the draft one says nothing.
    internal static IReadOnlyList<RequiredCheck> Current(IReadOnlyList<RequiredCheck> checks) =>
        [.. checks.Where(check => !SkippedForDraft(check) || !checks.Any(other => string.Equals(other.Name + " " + DraftMarker, check.Name, StringComparison.Ordinal)))];

    private static bool Bucket(RequiredCheck check, string bucket) => string.Equals(check.Bucket, bucket, StringComparison.OrdinalIgnoreCase);
}
