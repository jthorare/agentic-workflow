using Aw.Meta.Core.Github;

namespace Aw.Meta.Core.Gate;

/// <summary>Whether GitHub has a finished verdict on a head, for gate.localFallback.</summary>
public static class CiStanding
{
    /// <summary>What ci.yml puts in a check's name when a draft run skipped the long jobs.</summary>
    public const string DraftMarker = "(skipped: draft)";

    /// <summary>Why the checks are no verdict, or null when they are one: something that ran is red or cancelled, or everything is finished and green.</summary>
    /// <param name="checks">The checks at the head, open workflow runs included.</param>
    /// <param name="notStarted">The names of failed checks GitHub refused to start (quota or billing).</param>
    /// <returns>The reason, or null.</returns>
    public static string? NoVerdict(IReadOnlyList<RequiredCheck> checks, IReadOnlySet<string> notStarted)
    {
        ArgumentNullException.ThrowIfNull(checks);
        ArgumentNullException.ThrowIfNull(notStarted);
        var red = checks.Where(check => (Bucket(check, "fail") || Bucket(check, "cancel"))
            && !notStarted.Contains(check.Name) && (notStarted.Count == 0 || !check.Name.StartsWith("workflow ", StringComparison.Ordinal)));   // a refused run ends "failure" too
        if (red.Any())
        {
            return null;
        }

        if (notStarted.Count > 0)
        {
            return "GitHub did not start " + string.Join(", ", notStarted);
        }

        var pending = checks.Where(check => Bucket(check, "pending")).Select(check => check.Name).ToList();
        if (pending.Count > 0)
        {
            return "pending: " + string.Join(", ", pending);
        }

        if (checks.Any(check => check.Name.Contains(DraftMarker, StringComparison.Ordinal)))
        {
            return "the only run skipped the long jobs for a draft";
        }

        return checks.Any(check => Bucket(check, "pass")) ? null : "no check has passed or failed on this head";
    }

    private static bool Bucket(RequiredCheck check, string bucket) => string.Equals(check.Bucket, bucket, StringComparison.OrdinalIgnoreCase);
}
