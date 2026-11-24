namespace Aw.Meta.Features.ProblemSync;

/// <summary>One open problem of a session, merged across the call hashes that share its key.</summary>
/// <param name="Key">The problem key, "session|kind|resource|policy".</param>
/// <param name="Kind">The problem's kind.</param>
/// <param name="Resource">What to fix.</param>
/// <param name="Tool">The tool that failed.</param>
/// <param name="Failures">Failures recorded, added across the hashes.</param>
/// <param name="Denies">Calls denied, added across the hashes.</param>
/// <param name="Advisories">Calls advised on, added across the hashes.</param>
/// <param name="DistinctErrors">The largest count of different error texts any of the hashes had; null when the guard did not say.</param>
internal sealed record ProblemFacts(string Key, string Kind, string Resource, string Tool, int Failures, int Denies, int Advisories, int? DistinctErrors)
{
    internal string Tier => ProblemTier.Of(Failures);
}

/// <summary>One override the guard recorded.</summary>
/// <param name="Hash">The call hash that was let through.</param>
/// <param name="Kind">The kind of its problem.</param>
/// <param name="Reason">The reason given.</param>
/// <param name="At">When the guard recorded it, as the file has it.</param>
internal sealed record OverrideFacts(string Hash, string Kind, string Reason, string At)
{
    /// <summary>What dedupes an override: the file keeps only the last 20, so the pair (hash, at) names one.</summary>
    internal string Id => Hash + "|" + At;
}

/// <summary>What the retry guard's state file says now.</summary>
/// <param name="Problems">The open problems, one per key, ordered by key.</param>
/// <param name="Overrides">The overrides the file still holds, oldest first.</param>
internal sealed record GuardSnapshot(IReadOnlyList<ProblemFacts> Problems, IReadOnlyList<OverrideFacts> Overrides);

/// <summary>The failure tiers: 1, 2-3 and 4+.</summary>
internal static class ProblemTier
{
    internal static string Of(int failures) => failures >= 4 ? "4+" : failures >= 2 ? "2-3" : "1";
}
